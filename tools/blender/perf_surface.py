"""Preserve visible surface details when collapsing disconnected painted pieces."""
import numpy as np
from mathutils.bvhtree import BVHTree
from perf_fence import _paint_view, _world_and_mips


def make_tree(points, faces):
    return BVHTree.FromPolygons(points.tolist(), faces.tolist(), all_triangles=True)


class DetailView:
    def __init__(self, world, faces, uv, tree, mips, yaw, pitch):
        a,b = np.deg2rad([yaw,pitch])
        toward = np.array([np.cos(a)*np.cos(b), np.sin(a)*np.cos(b), np.sin(b)])
        self.eye, self.forward = 11*toward, -toward
        right = np.cross(self.forward,[0,0,1])
        right /= np.linalg.norm(right)
        up = np.cross(right,self.forward)
        self.axes = np.column_stack((right,up))
        self.focal = 1.
        self.focal = 320./np.ptp(self.project(world),axis=0).max()
        screen = self.project(world)
        lo,hi = np.floor(screen.min(0)).astype(int)-2, np.ceil(screen.max(0)).astype(int)+2
        xx,yy = np.meshgrid(np.arange(lo[0],hi[0])+.5,np.arange(lo[1],hi[1])+.5)
        self.shape = xx.shape
        self.rays = (self.forward+(xx[...,None]*right+yy[...,None]*up)/self.focal).reshape(-1,3)
        self.mips = mips
        source_mask, self.color, self.source_face = self.render(world,faces,uv,tree)
        # A source pixel surrounded on all eight sides is an interior sample.
        # Excluding the one-pixel contour avoids treating edge aliasing as a hole.
        self.interior = np.logical_and.reduce([np.roll(np.roll(source_mask,i,0),j,1)
                                                for i in (-1,0,1) for j in (-1,0,1)])

    def project(self, points):
        offset = points-self.eye
        return self.focal*(offset@self.axes)/(offset@self.forward)[:,None]

    def render(self, points, faces, uv, tree):
        ids = np.full(len(self.rays),-1,dtype=int)
        rgba = _paint_view(points,faces,uv,tree,self.eye,self.project(points),self.rays,False,self.mips,ids)
        rgba = rgba.reshape(*self.shape,4)
        rgb = np.maximum(0,rgba[:,:,:3])
        srgb = np.where(rgb<=.0031308,12.92*rgb,1.055*rgb**(1/2.4)-.055)
        return rgba[:,:,3]>.5,srgb,ids.reshape(self.shape)

    def changed_faces(self, world, faces, uv, ancestry, tree, region):
        mask,color,ids = self.render(world,faces,uv,tree)
        interior = self.interior if region is None else self.interior & region[self.source_face]
        holes = interior & ~mask
        color_error = 255*np.mean(abs(color-self.color),axis=2)
        threshold = 18 if region is None else 12
        bad = holes | (interior & mask & (color_error>threshold))
        return np.union1d(self.source_face[bad],ancestry[ids[bad & mask]])


def preserve_details(path, points, faces, uv, ui, reduce, region=None):
    # Both sides use exactly the same transform, original atlas and mip filter.
    # The solver locks the source and occluding triangles at each failed pixel.
    world,_,mips = _world_and_mips(path,points,points)
    world_by_local = {tuple(row):w for row,w in zip(points,world)}
    source_tree = make_tree(world,faces)
    views = [DetailView(world,faces,uv[ui],source_tree,mips,a,b)
             for a,b in ((-34,40),(56,35),(146,45),(-124,50))]
    _,indices = np.unique(points,axis=0,return_inverse=True)
    original = indices[faces]
    locked = set()
    for attempt in range(12):
        result = reduce(sorted(locked))
        reduced_points,reduced_faces,tex,_,ancestry = result
        vertices = np.asarray([world_by_local[tuple(p)] for p in reduced_points])
        reduced_tree = make_tree(vertices,reduced_faces)
        issues = np.unique(np.concatenate([view.changed_faces(vertices,reduced_faces,uv[tex],ancestry,reduced_tree,region)
                                           for view in views]))
        print(f"DETAIL {path.stem}: {len(reduced_faces)} tris, {len(issues)} source faces to protect",flush=True)
        if not len(issues):
            return result
        pins = set(original[issues].ravel().tolist())
        if pins <= locked:
            neighbors = np.any(np.isin(original,list(pins)),axis=1)
            pins.update(original[neighbors].ravel().tolist())
        if pins <= locked:
            break
        locked.update(pins)
    raise ValueError(f"Visible surface could not be preserved for {path.stem}")
