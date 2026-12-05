"""v4 pose-constrained weights, including the tiny B01 flank and ankle edges."""
import io
import sys

import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from rig_v4_weights import mobile_weights, solve_palette


def fit(points,graph,weights,poses,both):
    best=float("inf")
    result=weights
    for _ in range(6):
        candidate,checked,ratio=solve_palette(points,graph,weights,poses,both,goal=1.36,threshold=1.43)
        peak=ratio.max()
        if peak<best:
            best,result=peak,candidate
        bad=graph[checked[ratio>1.455]]
        if not len(bad):break
        # A different fourth influence on opposite ends of a tiny edge may
        # make the strain constraint infeasible. Give the two endpoints the
        # same four initial donors, then solve again with their neighbours.
        verts,ids=np.unique(bad,return_inverse=True)
        a,b=ids.reshape(-1,2).T
        graph_bad=coo_matrix((np.ones(len(a)),(a,b)),shape=(len(verts),len(verts)))
        n,labels=connected_components(graph_bad,directed=False)
        pooled=np.zeros((n,weights.shape[1]));np.add.at(pooled,labels,candidate[verts])
        pooled=mobile_weights(pooled/np.bincount(labels)[:,None])
        weights=candidate.copy();weights[verts]=pooled[labels]
    print("B01 sampled maximum strain",float(best),file=sys.stderr,flush=True)
    return result


if __name__=="__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()),allow_pickle=False) as data:
        weights=fit(**dict(data))
    buf=io.BytesIO();np.save(buf,weights)
    sys.stdout.buffer.write(buf.getvalue())
