from orc_author import *
from PIL import Image,ImageDraw
data=json.loads((ROOT/'CodexTemp/Orc/poses.json').read_text());mesh=np.load(ROOT/'CodexTemp/Orc/mesh.npz');verts=mesh['vertices'];weights=mesh['weights'];tri=mesh['triangles'];names=mesh['names']
vh=np.c_[verts,np.ones(len(verts))];inv={n:np.linalg.inv(data['bind'][n]) for n in names}
# OBJ coordinates already use Y-up; Unity's OBJ importer mirrors X for handedness.
obj=(ROOT/'Assets/ARMAS/Machado Magico/Meshes/Demon_axe.obj').read_text();av=np.array([[float(x) for x in l.split()[1:4]] for l in obj.splitlines() if l.startswith('v ')]);av[:,0]*=-1
at=[]
for l in obj.splitlines():
    if l.startswith('f '):
        ix=[int(t.split('/')[0])-1 for t in l.split()[1:]]
        for j in range(1,len(ix)-1):at.append([ix[0],ix[j],ix[j+1]])
at=np.array(at);am=np.eye(4);am[:3,:3]=R.from_quat([-.76377344,-.1056399,.17089017,-.6134223]).as_matrix()*.901592;am[:3,3]=[-.148,.033,.25]
def deform(frame):
    out=np.zeros((len(verts),3))
    for j,n in enumerate(names):out+=((np.array(frame['bones'][n])@inv[n]@vh.T).T[:,:3])*weights[:,j,None]
    return out
for name in ['Ataque','Ataque2','Ataque3','Morto','Parado','Andar','Correr','Dano','Dano2','Alerta']:
    frames=data['clips'][name];indices=list(dict.fromkeys(np.linspace(0,len(frames)-1,6).astype(int)))
    im=Image.new('RGB',(1800,720),(238,238,238));draw=ImageDraw.Draw(im)
    draw.text((12,8),'Offline mesh reconstruction - NOT a Unity preview',fill='black')
    for row,angle in enumerate([0,90]):
        for col,idx in enumerate(indices):
            f=frames[idx];v=deform(f)
            a=(np.array(f['bones']['Bip001 R Hand'])@am@np.c_[av,np.ones(len(av))].T).T[:,:3]
            polys=[(v[tri],np.array([120,155,82]))]
            if name!='Morto' or f['time']<.75:polys.append((a[at],np.array([155,95,60])))
            camera=R.from_euler('y',angle,degrees=True).as_matrix()
            faces=[]
            for triangles,color in polys:
                tr=triangles@camera.T
                normals=np.cross(tr[:,1]-tr[:,0],tr[:,2]-tr[:,0]);normals/=np.maximum(np.linalg.norm(normals,axis=1,keepdims=True),1e-8)
                shades=.40+.60*np.abs(normals@np.array([.3,.6,.74]))
                for face,shade in zip(tr,shades):
                    points=[(int(col*300+150+x*104),int(row*340+250-y*104)) for x,y,z in face]
                    faces.append((face[:,2].mean(),points,tuple(np.minimum(255,color*shade).astype(int))))
            for depth,points,color in sorted(faces,key=lambda x:x[0]):draw.polygon(points,fill=color)
            draw.line([(col*300,row*340+295),(col*300+300,row*340+295)],fill=(150,150,150))
            draw.text((col*300+10,row*340+35),f"{name} {f['time']:.2f}s {'front' if row==0 else 'side'}",fill='black')
    im.save(ROOT/f'CodexTemp/Orc/{name}.png')
