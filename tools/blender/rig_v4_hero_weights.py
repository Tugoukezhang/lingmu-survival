"""Hero weight solve in the project's SciPy Python, using the baked Blender poses."""
import io
import sys

import numpy as np
from scipy.sparse import coo_matrix, csr_matrix, diags
from scipy.sparse.csgraph import connected_components
from scipy.sparse.linalg import factorized

from rig_v4_weights import mobile_weights, solve_palette


def strains(points, edges, weights, poses):
    """Measure the same two references as pet_qa, in small batches of frames."""
    a, b = edges.T
    rows, bones = np.nonzero(weights)
    homogeneous = np.column_stack((points, np.ones(len(points)))).astype(np.float32)
    terms = (weights[rows, bones, None] * homogeneous[rows]).astype(np.float32)
    skin = csr_matrix((terms.ravel(), (np.repeat(rows, 4),
                                       (4*bones[:, None] + np.arange(4)).ravel())),
                      shape=(len(points), 4*weights.shape[1]))
    idle = skin @ poses[0].transpose(0, 2, 1).reshape(-1, 3)
    idle_len = np.linalg.norm(idle[a] - idle[b], axis=1)
    bind_len = np.linalg.norm(points[a] - points[b], axis=1)
    valid = (idle_len > 1e-6) & (bind_len > 1e-6)
    reference = np.maximum(np.maximum(idle_len, bind_len), 1e-9)
    peak = np.ones(len(edges))
    crowded = np.zeros(len(edges), dtype=bool)
    max_count = 0
    # Leave three edges of margin when selecting a frame for a density repair.
    allowed_count = int(0.001 * len(edges))
    for start in range(0, len(poses), 24):
        part = poses[start:start+24]
        xyz = (skin @ part.transpose(1, 3, 0, 2).reshape(skin.shape[1], -1))
        xyz = xyz.reshape(len(points), len(part), 3)
        delta = xyz[a] - xyz[b]
        ratio = np.sqrt(np.sum(delta*delta, axis=2)) / reference[:, None]
        ratio[~valid] = 1.0
        peak = np.maximum(peak, ratio.max(axis=1))
        counts = (ratio > 1.4999).sum(axis=0)
        max_count = max(max_count, int(counts.max()))
        frames = counts > allowed_count - 3
        if np.any(frames):
            crowded |= (ratio[:, frames] > 1.475).any(axis=1)
    return peak, max_count, crowded


def components(n, edges):
    graph = csr_matrix((np.ones(len(edges)), edges.T), shape=(n, n))
    return connected_components(graph, directed=False, return_labels=True)[1]


def diffuse(points, edges, seed, poses):
    """Spread steep anatomical gradients along the surface before the four-weight solve."""
    a, b = edges.T
    length = np.linalg.norm(points[a] - points[b], axis=1)
    mass = np.bincount(a, length**2, len(points)) + np.bincount(b, length**2, len(points))
    mass = np.clip(mass / np.median(mass), 0.25, 3)
    # Small seam edges share a weight variable. Every measurement still uses
    # the original two positions, and export retains every FBX control point.
    group = components(len(points), edges[length < 0.00145 * np.ptp(points[:, 2])])
    group_mass = np.bincount(group, mass)
    cols = np.flatnonzero(seed.any(axis=0))
    rest = np.zeros((len(group_mass), len(cols)))
    np.add.at(rest, group, mass[:, None] * seed[:, cols])
    rest /= group_mass[:, None]
    left, right = group[edges].T
    stiffness = np.zeros(len(edges))
    weights = seed.copy()
    for _ in range(59):
        peak, _, _ = strains(points, edges, weights, poses)
        hot = (peak > 1.453) & (left != right)
        if not np.any(hot):
            break
        gain = np.clip((peak[hot] - 1.44) / (peak[hot] - 1), 0, 0.86)
        stiffness[hot] = np.minimum((stiffness[hot] + 0.8) * (1 + 2*gain), 1e5)
        active = stiffness > 0
        i, j, s = left[active], right[active], stiffness[active]
        degree = group_mass + np.bincount(i, s, len(rest)) + np.bincount(j, s, len(rest))
        laplace = coo_matrix((np.r_[-s, -s], (np.r_[i, j], np.r_[j, i])),
                             shape=(len(rest), len(rest))).tocsc()
        smooth = factorized(diags(degree).tocsc() + laplace)(group_mass[:, None] * rest)
        weights[:, cols] = mobile_weights(np.maximum(smooth, 0))[group]
    return weights


def polish_patch(points, edges, weights, poses, fixed, goal, threshold):
    for _ in range(4):
        solved, checked, ratios = solve_palette(points, edges, weights, poses, True,
                                               fixed=fixed, goal=goal, threshold=threshold)
        if ratios.max() < 1.78:
            break
        # An endpoint with a different fourth bone can be infeasible after
        # the 2% cutoff. Give just that pair a common choice of influences.
        high = edges[checked[ratios > 1.65]]
        mass = np.bincount(high.ravel(), minlength=len(solved))
        free = (mass > 0) & ~fixed
        if not np.any(free):
            break
        total = np.zeros_like(solved)
        average = (solved[high[:, 0]] + solved[high[:, 1]]) * 0.5
        for end in high.T:
            np.add.at(total, end, average)
        weights = solved.copy()
        weights[free] = mobile_weights(total[free] / mass[free, None])
    return solved


def preserve_grip(points, edges, weights, poses, original, thumb):
    """Retain the sparsely painted right thumb whose proximal bend helps close the tool grip."""
    a, b = edges.T
    length = np.linalg.norm(points[a] - points[b], axis=1)
    stiffness = 1 / np.maximum(length, np.median(length)*0.1)
    adjacency = csr_matrix((np.r_[stiffness, stiffness], (np.r_[a, b], np.r_[b, a])),
                           shape=(len(points), len(points)))
    degree = np.maximum(np.asarray(adjacency.sum(axis=1)).ravel(), 1)
    proximal, middle, tip = thumb
    region = original[:, proximal] + 0.5*original[:, middle] + 0.2*original[:, tip]
    for _ in range(5):
        region = 0.5*region + 0.5*(adjacency @ region)/degree
    t = np.clip(region / 0.15, 0, 1)
    t = t*t*(3 - 2*t)
    t[t < 1e-5] = 0
    seed = weights.copy()
    rows = t > 0
    seed[rows] = mobile_weights((1-t[rows, None])*weights[rows] + t[rows, None]*original[rows])
    free = np.max(np.abs(seed-weights), axis=1) > 1e-8
    for _ in range(2):
        free[edges[free[a] | free[b]]] = True
    vertices, local = np.unique(edges[free[a] | free[b]], return_inverse=True)
    weights[vertices] = polish_patch(points[vertices], local.reshape(-1, 2), seed[vertices],
                                     poses, ~free[vertices], 1.45, 1.48)
    return weights


def solve(points, edges, seed, poses, counts, original, thumb):
    # sample_transforms orders idle first, including its first frame as pose 0.
    starts = np.r_[0, counts.cumsum()[:-1]]
    sample = np.unique(np.concatenate([np.linspace(start, start+n-1, min(n, 18)).round().astype(int)
                                       for start, n in zip(starts, counts)]))
    weights = diffuse(points, edges, seed, poses[sample])
    a, b = edges.T
    for _ in range(7):
        peak, count, crowded = strains(points, edges, weights, poses)
        print(f"Hero every-frame strain {peak.max():.5f}, {count}/{len(edges)} edges over 1.5x",
              file=sys.stderr, flush=True)
        if peak.max() < 1.79 and count <= int(0.001 * len(edges)):
            break
        if peak.max() > 1.786:
            hot, goal, threshold = peak > 1.735, 1.67, 1.735
        else:
            hot, goal, threshold = crowded, 1.45, 1.480
        free = np.zeros(len(points), dtype=bool)
        free[edges[hot]] = True
        for _ in range(3):
            free[edges[free[a] | free[b]]] = True
        affected = np.flatnonzero(free[a] | free[b])
        labels = components(len(points), edges[affected])[a[affected]]
        order = np.argsort(labels)
        patches = np.split(affected[order], np.flatnonzero(np.diff(labels[order])) + 1)
        for ids in sorted(patches, key=len, reverse=True):
            vertices, local = np.unique(edges[ids], return_inverse=True)
            weights[vertices] = polish_patch(points[vertices], local.reshape(-1, 2),
                                             weights[vertices], poses, ~free[vertices],
                                             goal, threshold)
    weights = preserve_grip(points, edges, weights, poses, original, thumb)
    peak, count, _ = strains(points, edges, weights, poses)
    if peak.max() > 1.8 or count > int(0.001 * len(edges)):
        raise RuntimeError(f"Final hero strain {peak.max():.5f}, {count} edges over 1.5x")
    return weights


if __name__ == "__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as source:
        result = solve(**dict(source))
    out = io.BytesIO()
    np.save(out, result)
    sys.stdout.buffer.write(out.getvalue())
