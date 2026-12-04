"""Refine skin weights against posed edges. Positions, topology and actions are read-only."""
import io
from pathlib import Path
import shutil
import subprocess
import sys

import numpy as np


def read_weights(mesh, names):
    weights = np.zeros((len(mesh.data.vertices), len(names)))
    columns = {g.index: names.index(g.name) for g in mesh.vertex_groups if g.name in names}
    for v in mesh.data.vertices:
        for g in v.groups:
            if g.group in columns:
                weights[v.index, columns[g.group]] = g.weight
    return weights


def write_weights(mesh, names, weights):
    vertices = list(range(len(weights)))
    for col, name in enumerate(names):
        group = mesh.vertex_groups.get(name)
        rows = np.flatnonzero(weights[:, col])
        if group is None:
            if not len(rows):
                continue
            group = mesh.vertex_groups.new(name=name)
        else:
            group.remove(vertices)
        for i in rows:
            group.add([int(i)], float(weights[i, col]), "REPLACE")


def mobile_weights(weights):
    """Fade competing fourth/fifth influences before pruning to avoid support switches."""
    cutoff = np.partition(weights, -5, axis=1)[:, -5, None]
    kept = np.maximum(weights - cutoff, 0.0)
    empty = np.flatnonzero(kept.sum(axis=1) < 1e-10)
    kept[empty, weights[empty].argmax(axis=1)] = 1.0
    kept /= kept.sum(axis=1, keepdims=True)
    kept[kept < 0.02] = 0.0
    return kept / kept.sum(axis=1, keepdims=True)


def sample_transforms(arm, names, frames_per_clip):
    """World-space linear blend skin transforms, including baked/driven volume helpers."""
    import bpy
    scene = bpy.context.scene
    previous = arm.animation_data.action
    frame = scene.frame_current
    world_inv = arm.matrix_world.inverted()
    inverse_bind = [arm.data.bones[n].matrix_local.inverted() @ world_inv for n in names]
    poses = []
    actions = sorted(bpy.data.actions, key=lambda a: a.name.split("|")[-1].split(".")[0] != "idle")
    try:
        for act in actions:
            arm.animation_data.action = act
            lo, hi = (int(round(f)) for f in act.frame_range)
            frames = np.unique(np.linspace(lo, hi, min(hi - lo + 1, frames_per_clip)).round().astype(int))
            for f in frames:
                scene.frame_set(int(f))
                world = arm.matrix_world
                poses.append([np.asarray(world @ arm.pose.bones[n].matrix @ inv)[:3]
                              for n, inv in zip(names, inverse_bind)])
    finally:
        arm.animation_data.action = previous
        scene.frame_set(frame)
    return np.asarray(poses, dtype=np.float32)


def solve_palette(points, graph, weights, poses, both, *, fixed=None, goal=1.43, threshold=1.475):
    """Add tangent constraints at the worst pose of each overlong edge.

    Each linear program minimizes deviations from the anatomical weights. Keeping
    earlier constraints prevents fixing a tear by moving it to an adjacent edge.
    """
    from scipy import sparse
    from scipy.optimize import linprog

    palette = np.argsort(-weights, axis=1, kind="stable")[:, :4]
    initial = np.take_along_axis(weights, palette, axis=1)
    values = initial.copy()
    support = initial > 0
    homogeneous = np.column_stack((points, np.ones(len(points)))).astype(np.float32)
    bone_xyz = np.empty((len(poses), len(points), 4, 3), np.float32)
    for i, pose in enumerate(poses):
        bone_xyz[i] = np.einsum("vkjd,vd->vkj", pose[palette], homogeneous)
    a, b = graph.T
    bind = np.linalg.norm(points[a] - points[b], axis=1)
    history = []
    check = np.arange(len(graph))
    for iteration in range(33):
        vertices, links = np.unique(graph[check], return_inverse=True)
        la, lb = links.reshape(-1, 2).T
        xyz = np.einsum("fvkj,vk->fvj", bone_xyz[:, vertices], values[vertices].astype(np.float32))
        idle = xyz[0, la] - xyz[0, lb]
        idle_len = np.linalg.norm(idle, axis=1)
        ref_bind = bind[check]
        reference = np.maximum(ref_bind, idle_len) if both else idle_len
        valid = (idle_len > 1e-6) & ((ref_bind > 1e-6) if both else True)
        worst = np.zeros(len(check))
        frame = np.zeros(len(check), dtype=int)
        for f, pose_xyz in enumerate(xyz):
            length = np.linalg.norm(pose_xyz[la] - pose_xyz[lb], axis=1)
            bigger = length > worst
            worst[bigger] = length[bigger]
            frame[bigger] = f
        bad = np.flatnonzero(valid & (worst > threshold * reference))
        if not len(bad) or iteration == 32:
            break
        ids = check[bad]
        aa, bb, f = a[ids], b[ids], frame[bad]
        unit = (xyz[f, la[bad]] - xyz[f, lb[bad]]) / worst[bad, None]
        ga = np.einsum("ekj,ej->ek", bone_xyz[f, aa], unit)
        gb = -np.einsum("ekj,ej->ek", bone_xyz[f, bb], unit)
        # The tangent to the idle length is a lower bound even as the weights
        # move. This also handles edges which shorten when the arms come down.
        use_idle = (idle_len[bad] > bind[ids]) if both else np.ones(len(bad), bool)
        idle_dir = idle[bad] * (goal * use_idle / idle_len[bad])[:, None]
        ga -= np.einsum("ekj,ej->ek", bone_xyz[0, aa], idle_dir)
        gb += np.einsum("ekj,ej->ek", bone_xyz[0, bb], idle_dir)
        rhs = goal * bind[ids] * (~use_idle) - (ga * initial[aa] + gb * initial[bb]).sum(1)
        ref = reference[bad]
        history.append((ids, ga / ref[:, None], gb / ref[:, None], rhs / ref))
        ids, ca, cb, bounds = (np.concatenate(col) for col in zip(*history))
        unique_edges, edge_slack = np.unique(ids, return_inverse=True)
        verts, inverse = np.unique(graph[ids], return_inverse=True)
        var_a, var_b = inverse.reshape(-1, 2).T
        n, m, k = 4 * len(verts), len(ids), len(unique_edges)
        columns = np.column_stack((4 * var_a[:, None] + np.arange(4), 4 * var_b[:, None] + np.arange(4)))
        cuts = sparse.csr_matrix((np.column_stack((ca, cb)).ravel(), (np.repeat(np.arange(m), 8), columns.ravel())),
                                 shape=(m, n))
        slacks = sparse.csr_matrix((-np.ones(m), (np.arange(m), edge_slack)), shape=(m, k))
        eye = sparse.eye(n, format="csr")
        # Variables: weight changes, absolute changes, per-edge excess, maximum excess.
        ub = sparse.bmat([[cuts, None, slacks, None], [eye, -eye, None, None], [-eye, -eye, None, None],
                          [None, None, sparse.eye(k), -np.ones((k, 1))]], format="csr")
        rowsum = sparse.kron(sparse.eye(len(verts)), np.ones((1, 4)), format="csr")
        eq = sparse.hstack((rowsum, sparse.csr_matrix((len(verts), n + k + 1))), format="csr")
        lo = np.where(support[verts], 0.020001, 0) - initial[verts]
        hi = support[verts].astype(float) - initial[verts]
        limits = np.vstack((np.column_stack((lo.ravel(), hi.ravel())),
                            np.tile((0, np.inf), (n + k + 1, 1))))
        if fixed is not None:
            # The last ring of a local solve also borders edges outside this graph.
            limits[np.flatnonzero(np.repeat(fixed[verts], 4))] = (0, 0)
        costs = np.r_[np.zeros(n), np.ones(n), np.full(k, 100.0), 10000.0]
        sol = linprog(costs, A_ub=ub, b_ub=np.r_[bounds, np.zeros(2*n+k)], A_eq=eq,
                      b_eq=np.zeros(len(verts)), bounds=limits, method="highs")
        if not sol.success:
            raise RuntimeError(sol.message)
        updated = initial[verts] + sol.x[:n].reshape(-1, 4)
        if np.max(abs(updated - values[verts])) < 1e-7:
            break
        values[verts] = updated
        # Every edge outside this one-ring still has its initially feasible weights.
        check = np.flatnonzero(np.isin(a, verts) | np.isin(b, verts))
    result = np.zeros_like(weights)
    np.put_along_axis(result, palette, np.maximum(values, 0), axis=1)
    ratio = np.where(valid, worst / np.maximum(reference, 1e-9), 1)
    return result / result.sum(axis=1, keepdims=True), check, ratio


def solve_strain(points, graph, weights, poses, both):
    result, checked, ratio = solve_palette(points, graph, weights, poses, both)
    limit = 1.76 if both else 1.96
    for _ in range(2):
        if ratio.max() <= limit:
            break
        # A fixed four-bone palette can leave a short edge infeasible even with
        # optimal weights. Share the palettes at just the unresolved endpoints,
        # then solve again with their neighbouring edges as constraints.
        a, b = graph[checked[ratio > limit - 0.10]].T
        total = np.zeros_like(result)
        mass = np.bincount(a, minlength=len(result)) + np.bincount(b, minlength=len(result))
        np.add.at(total, a, (result[a] + result[b]) * 0.5)
        np.add.at(total, b, (result[a] + result[b]) * 0.5)
        mask = mass > 0
        seed = result.copy()
        seed[mask] = mobile_weights(total[mask] / mass[mask, None])
        candidate, edges, score = solve_palette(points, graph, seed, poses, both)
        if score.max() >= ratio.max():
            break
        result, checked, ratio = candidate, edges, score
    return result


def refine_weights(arm, names, co, edges, weights, both, *, seed_only=False):
    # Coincident FBX seam copies use the same weights. Only the weight graph is welded.
    points, copies = np.unique(co, axis=0, return_inverse=True)
    w = np.zeros((len(points), len(names)))
    np.add.at(w, copies, weights)
    w /= np.bincount(copies)[:, None]
    graph = np.unique(np.sort(copies[edges], axis=1), axis=0)
    a, b = graph[graph[:, 0] != graph[:, 1]].T
    graph = np.column_stack((a, b))
    length = np.linalg.norm(points[a] - points[b], axis=1)
    # A sub-millimetre cuff edge can have identical bind weights at both ends.
    # Independent smoothing followed by 2% pruning can put a bone on just one
    # end and tear the cuff. Keep the original palette on such split pairs.
    close = graph[length < 0.001 * np.ptp(points[:, 2])]
    same = close[np.max(abs(w[close[:, 0]] - w[close[:, 1]]), axis=1) < 1e-6]
    candidates, pair_indices = np.unique(same, return_inverse=True)
    before = mobile_weights(w[candidates])
    stiffness = 1 / np.maximum(length, np.median(length) * 0.10)
    degree = np.bincount(a, stiffness, len(w)) + np.bincount(b, stiffness, len(w))
    for _ in range(4 if both else 12):
        delta = stiffness[:, None] * (w[b] - w[a])
        change = np.zeros_like(w)
        np.add.at(change, a, delta)
        np.add.at(change, b, -delta)
        w += 0.48 * change / np.maximum(degree[:, None], 1)

    mobile = mobile_weights(w)
    split = np.any((mobile[same[:, 0]] > 0) != (mobile[same[:, 1]] > 0), axis=1)
    repair = np.unique(pair_indices.reshape(-1, 2)[split])
    mobile[candidates[repair]] = before[repair]
    if seed_only:
        return mobile[copies]
    poses = sample_transforms(arm, names, 32)
    # Blender's bundled Python lacks SciPy. Transfer arrays in memory to the
    # local scientific Python used by the project review tools.
    request = io.BytesIO()
    np.savez(request, points=points, graph=graph, weights=mobile, poses=poses, both=both)
    solved = subprocess.run([shutil.which("python") or "python", "-B", str(Path(__file__).resolve())],
                            input=request.getvalue(), stdout=subprocess.PIPE, check=True)
    return np.load(io.BytesIO(solved.stdout), allow_pickle=False)[copies]


if __name__ == "__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as data:
        weights = solve_strain(**dict(data))
    output = io.BytesIO()
    np.save(output, weights)
    sys.stdout.buffer.write(output.getvalue())
