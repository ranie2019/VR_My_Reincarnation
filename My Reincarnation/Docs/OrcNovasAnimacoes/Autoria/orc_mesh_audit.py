import bpy, json, numpy as np
from pathlib import Path
root=Path(__file__).resolve().parents[3]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(root/'Assets/INIMIGOS/Orque Chefe/Orc.FBX'),use_anim=False)
arm=next(o for o in bpy.data.objects if o.type=='ARMATURE')
mesh=max((o for o in bpy.data.objects if o.type=='MESH'),key=lambda o:len(o.data.vertices))
data=json.loads((root/'CodexTemp/Orc/poses.json').read_text())
names=[b.name for b in arm.data.bones if b.name in data['bind']]
u=np.array([np.array(data['bind'][n])[:3,3] for n in names]); b=np.array([arm.matrix_world@arm.data.bones[n].head_local for n in names])
# An affine coordinate conversion fitted to common rest joints, independently checked by residual.
conv=np.linalg.lstsq(np.c_[u,np.ones(len(u))],b,rcond=None)[0].T
G=np.eye(4);G[:3]=conv
res=np.linalg.norm(np.c_[u,np.ones(len(u))]@conv.T-b,axis=1)
verts=np.array([mesh.matrix_world@v.co for v in mesh.data.vertices]);verts=(np.linalg.inv(G)@np.c_[verts,np.ones(len(verts))].T).T[:,:3]
weights=np.zeros((len(verts),len(names)))
for v in mesh.data.vertices:
    for group in v.groups:
        name=mesh.vertex_groups[group.group].name
        if name in names:weights[v.index,names.index(name)]=group.weight
mesh.data.calc_loop_triangles()
triangles=np.array([list(t.vertices) for t in mesh.data.loop_triangles])
np.savez_compressed(root/'CodexTemp/Orc/mesh.npz',vertices=verts,weights=weights,triangles=triangles,names=names)
report={'mesh':mesh.name,'vertices':len(verts),'triangles':len(triangles),'joint_fit_max_error':float(max(res)),'blendshapes':[] if mesh.data.shape_keys is None else [k.name for k in mesh.data.shape_keys.key_blocks],'jaw_weights':{n:int(np.count_nonzero(weights[:,names.index(n)])) for n in names if 'Mouth' in n},'mesh_bounds':[verts.min(axis=0).tolist(),verts.max(axis=0).tolist()]}
(root/'CodexTemp/Orc/mesh_audit.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report))
