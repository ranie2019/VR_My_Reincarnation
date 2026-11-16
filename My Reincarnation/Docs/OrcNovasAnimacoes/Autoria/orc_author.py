from pathlib import Path
import re,json,hashlib,copy,uuid
import numpy as np
from scipy.spatial.transform import Rotation as R
ROOT=Path(__file__).resolve().parents[3]
SRC=ROOT/'Assets/INIMIGOS/Orque Chefe'
OUT=SRC/'AnimacoesNovas'
text=(SRC/'Orc.prefab').read_text(encoding='utf-8-sig')
blocks={int(i):(int(k),s) for k,i,s in re.findall(r'--- !u!(\d+) &(-?\d+)(.*?)(?=--- !u!|\Z)',text,re.S)}
def vec(s,key):
    return np.array([float(v) for v in re.search(r'  '+key+r': \{([^}]+)\}',s)[1].replace(' ','').split(',') for v in [v.split(':')[1]]])
nodes={}
for i,(k,s) in blocks.items():
    if k!=4 or 'm_LocalPosition:' not in s: continue
    gid=int(re.search(r'm_GameObject: \{fileID: (\d+)',s)[1])
    nodes[i]=dict(name=re.search(r'm_Name: (.+)',blocks[gid][1])[1].strip(),parent=int(re.search(r'm_Father: \{fileID: (\d+)',s)[1]),p=vec(s,'m_LocalPosition'),q=vec(s,'m_LocalRotation'),s=vec(s,'m_LocalScale'))
def path(i):
    n=nodes[i]
    return (path(n['parent'])+'/' if n['parent'] and nodes[n['parent']]['parent'] else '')+n['name'] if n['parent'] else ''
for i,n in nodes.items():n['path']=path(i)
rig={n['name']:n for n in nodes.values()}
ids={n['name']:i for i,n in nodes.items()}
def world(pose):
    cache={}
    def calc(i):
        if i in cache:return cache[i]
        n=pose[i]; m=np.eye(4);m[:3,:3]=R.from_quat(n['q']).as_matrix()@np.diag(n['s']);m[:3,3]=n['p']
        cache[i]=calc(n['parent'])@m if n['parent'] else m
        return cache[i]
    for i in pose:calc(i)
    return cache

def reference():
    pose=copy.deepcopy(nodes)
    root=ids['Orc'];pose[root]['q']=np.array([0.,0,0,1]);pose[root]['s']=np.ones(3)
    s=(SRC/'Animacao/Parado.anim').read_text()
    lookup={n['path']:i for i,n in pose.items()}
    for kind,sec in re.findall(r'  m_(Rotation|Position|Scale)Curves:\n(.*?)(?=\n  m_)',s,re.S):
        for b,p in re.findall(r'  - curve:(.*?)    path: ([^\n]*)',sec,re.S):
            v=np.array([float(x) for x in re.findall(r'[xyzw]: ([-\d.e+]+)',re.search(r'value: (.+)',b)[1])])
            if p in lookup:pose[lookup[p]][{'Rotation':'q','Position':'p','Scale':'s'}[kind]]=v
    return pose

def unit(x):return x/max(np.linalg.norm(x),1e-9)
def align(a,b):
    a,b=unit(a),unit(b); c=np.cross(a,b);d=np.dot(a,b)
    return R.from_quat(np.r_[c,1+d]) if d>-.9999 else R.from_rotvec(unit(np.cross(a,[0,1,0]))*np.pi)
def rotate_world(pose,name,euler):
    i=ids[name]; w=world(pose); parent=pose[i]['parent']; pr=R.from_matrix(w[parent][:3,:3]/np.linalg.norm(w[parent][:3,:3],axis=0))
    pose[i]['q']=(pr.inv()*R.from_euler('xyz',euler,degrees=True)*pr*R.from_quat(pose[i]['q'])).as_quat()
def move_world(pose,name,delta):
    i=ids[name];w=world(pose);pose[i]['p']+=np.linalg.inv(w[pose[i]['parent']][:3,:3])@np.array(delta)
def ik(pose,side,limb,target,pole):
    names=([f'Bip001 {side} UpperArm',f'Bip001 {side} Forearm',f'Bip001 {side} Hand'] if limb=='arm' else [f'Bip001 {side} Thigh',f'Bip001 {side} Calf',f'Bip001 {side} Foot'])
    a,b,c=[ids[n] for n in names];w=world(pose);A,B,C=[w[i][:3,3] for i in [a,b,c]]; l1=np.linalg.norm(B-A);l2=np.linalg.norm(C-B)
    direction=unit(np.array(target)-A);dist=np.clip(np.linalg.norm(np.array(target)-A),abs(l1-l2)+.001,l1+l2-.001)
    height=(l1*l1-l2*l2+dist*dist)/(2*dist);perp=unit(np.array(pole)-A-direction*np.dot(np.array(pole)-A,direction))
    elbow=A+direction*height+perp*np.sqrt(max(0,l1*l1-height*height))
    for i,j,dest in [(a,b,elbow),(b,c,A+direction*dist)]:
        w=world(pose); rot=align(w[j][:3,3]-w[i][:3,3],dest-w[i][:3,3]);parent=pose[i]['parent'];pr=R.from_matrix(w[parent][:3,:3]/np.linalg.norm(w[parent][:3,:3],axis=0))
        pose[i]['q']=(pr.inv()*rot*pr*R.from_quat(pose[i]['q'])).as_quat()

def meta(p):
    f=Path(str(p)+'.meta')
    if not f.exists():f.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n')
    return re.search(r'guid: (\w+)',f.read_text())[1]
def emit_clip(name,times,poses,loop=False,events=()):
    lines=['%YAML 1.1','%TAG !u! tag:unity3d.com,2011:','--- !u!74 &7400000','AnimationClip:','  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}',f'  m_Name: {name}','  serializedVersion: 7','  m_Legacy: 0','  m_Compressed: 0','  m_UseHighQualityCurve: 1']
    count=0
    for kind,key in [('Rotation','q'),('Euler','none'),('Position','p'),('Scale','s')]:
        curves=[]
        if key!='none':
            for i,n in poses[0].items():
                if not n['path'].startswith('Osso'):continue
                # Explicit neutral rotation prevents an interrupted attack leaking into locomotion.
                vals=np.array([p[i][key] for p in poses]); varying=np.max(np.abs(vals-vals[0]))>1e-6
                if key!='q' and not varying and n['name'] not in ['Osso','Bip001 Pelvis','Belly']:continue
                if key=='q':
                    for j in range(1,len(vals)):
                        if np.dot(vals[j-1],vals[j])<0:vals[j]*=-1
                ts=np.array(times) if varying else np.array([times[0],times[-1]])
                if not varying:vals=vals[[0,-1]]
                slopes=np.zeros_like(vals)
                if varying:
                    for j in range(1,len(ts)-1):
                        prev=(vals[j]-vals[j-1])/(ts[j]-ts[j-1]);nxt=(vals[j+1]-vals[j])/(ts[j+1]-ts[j])
                        slopes[j]=np.where(prev*nxt>0,2*prev*nxt/(prev+nxt+1e-30),0)
                    if loop:slopes[0]=slopes[-1]=(vals[1]-vals[-2])/(ts[1]-ts[0]+ts[-1]-ts[-2])
                def vstr(v):return '{'+', '.join(f'{c}: {x:.8f}' for c,x in zip('xyzw',v))+'}'
                curves+=['  - curve:','      serializedVersion: 2','      m_Curve:']
                for t,v,d in zip(ts,vals,slopes):
                    curves+=['      - serializedVersion: 3',f'        time: {t:.7f}','        value: '+vstr(v),'        inSlope: '+vstr(d),'        outSlope: '+vstr(d),'        tangentMode: 0','        weightedMode: 0','        inWeight: '+vstr(np.ones(len(v))/3),'        outWeight: '+vstr(np.ones(len(v))/3)];count+=1
                curves+=['      m_PreInfinity: 2','      m_PostInfinity: 2','      m_RotationOrder: 4',f"    path: {n['path']}"]
        lines+=['  m_'+kind+'Curves:'+('' if curves else ' []')]+curves
    lines+=['  m_FloatCurves: []','  m_PPtrCurves: []','  m_SampleRate: 30','  m_WrapMode: 0','  m_Bounds:','    m_Center: {x: 0, y: 0.4, z: 0}','    m_Extent: {x: 2, y: 2, z: 2}','  m_ClipBindingConstant:','    genericBindings: []','    pptrCurveMapping: []','  m_AnimationClipSettings:','    serializedVersion: 2','    m_AdditiveReferencePoseClip: {fileID: 0}','    m_AdditiveReferencePoseTime: 0','    m_StartTime: 0',f'    m_StopTime: {times[-1]}','    m_OrientationOffsetY: 0','    m_Level: 0','    m_CycleOffset: 0','    m_HasAdditiveReferencePose: 0',f'    m_LoopTime: {int(loop)}','    m_LoopBlend: 0','    m_LoopBlendOrientation: 0','    m_LoopBlendPositionY: 0','    m_LoopBlendPositionXZ: 0','    m_KeepOriginalOrientation: 1','    m_KeepOriginalPositionY: 1','    m_KeepOriginalPositionXZ: 1','    m_HeightFromFeet: 0','    m_Mirror: 0','  m_EditorCurves: []','  m_EulerEditorCurves: []','  m_HasGenericRootTransform: 0','  m_HasMotionFloatCurves: 0','  m_Events:'+('' if events else ' []')]
    for time,fn in events:lines += [f'  - time: {time}',f'    functionName: {fn}','    data: ','    objectReferenceParameter: {fileID: 0}','    floatParameter: 0','    intParameter: 0','    messageOptions: 0']
    p=OUT/(name+'.anim');p.write_text('\n'.join(lines)+'\n');meta(p)
    print(name,'keys',count,'duration',times[-1]);return dict(name=name,duration=times[-1],keys=count)
if __name__=='__main__':
    w=world(nodes)
    for i,n in nodes.items():
        if n['path'].startswith('Osso'):
            print(n['path'], 'pos',np.round(w[i][:3,3],3),'rot',np.round(R.from_quat(n['q']).as_euler('xyz',degrees=True),1))
    for f in (SRC/'Animacao').glob('*.anim'):
        s=f.read_text(); print(f.stem, 'length',re.search(r'm_StopTime: (.+)',s)[1], 'keys',s.count('        time:'),'paths',len(set(re.findall(r'    path: (.+)',s))))
    snap={str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in list((SRC/'Animacao').glob('*'))+[SRC/'Orc.prefab',SRC/'Orc.controller',SRC/'Orc.FBX',ROOT/'Assets/Scenes/Cena Principal.unity']}
    (ROOT/'CodexTemp/Orc').mkdir(exist_ok=True)
    (ROOT/'CodexTemp/Orc/preserved.json').write_text(json.dumps(snap,indent=2))
