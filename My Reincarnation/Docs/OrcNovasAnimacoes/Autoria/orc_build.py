from orc_author import *
import math
OUT.mkdir(exist_ok=True);meta(OUT)
base=reference();bw=world(base)
summaries=[];allposes={}
def pose():return copy.deepcopy(base)
def finish(name,times,ps,loop=False,events=()):
    summaries.append(emit_clip(name,times,ps,loop,events));allposes[name]=(times,ps)
def arm(p,side,target):ik(p,side,'arm',target,[1.25 if side=='R' else -1.25,.65,-.2])
axe_rotation=R.from_quat([-.76377344,-.1056399,.17089017,-.6134223])
def wrist(p,shaft,edge):
    y=unit(np.array(shaft,dtype=float));x=unit(np.array(edge,dtype=float)-y*np.dot(edge,y));z=np.cross(x,y)
    desired=R.from_matrix(np.column_stack([x,y,z]))*axe_rotation.inv()
    i=ids['Bip001 R Hand'];w=world(p);pr=w[p[i]['parent']][:3,:3];pr/=np.linalg.norm(pr,axis=0)
    p[i]['q']=(R.from_matrix(pr).inv()*desired).as_quat()
def relaxed(p):
    arm(p,'R',[.80,.28,.33]);arm(p,'L',[-.74,.24,.26])
    wrist(p,[.4,.75,.5],[0,-.55,.83])
# Idle: breathing, short glance with an asymmetric dwell, return to neutral.
times=[0,.6,1.2,1.8,2.5,3.1,3.7,4.4,5.2]
ps=[]
for j,t in enumerate(times):
    p=pose(); breath=math.sin(2*math.pi*t/5.2)
    rotate_world(p,'Bip001 Spine1',[1.0*breath,0,0]);p[ids['Belly']]['s']*=1+.012*breath
    glance=[0,0,18,22,5,-20,-24,-7,0][j]
    rotate_world(p,'Bip001 Neck',[0,glance*.25,0]);rotate_world(p,'Bip001 Head',[0,glance*.75,0]);relaxed(p);ps.append(p)
ps[-1]=copy.deepcopy(ps[0]);finish('Parado',times,ps,True)
base=copy.deepcopy(ps[0]);bw=world(base)
# Feet are targeted in model space, keeping each planted foot at constant ground height.
for name,duration,speed,stance,lift in [('Andar',.86,1.4,.55,.065),('Correr',.52,2.6,.42,.12)]:
    times=np.linspace(0,duration,17);ps=[]
    for t in times:
        phase=t/duration;p=pose();swing=math.sin(phase*2*math.pi)
        move_world(p,'Bip001 Pelvis',[.023*swing,-.015+.013*math.cos(4*math.pi*phase),0])
        rotate_world(p,'Bip001 Spine1',[(8 if name=='Correr' else 2),4*swing,2*swing])
        for side,offset in [('R',0),('L',.5)]:
            f=(phase+offset)%1;step=speed/1.8*duration*stance
            if f<stance:z=step/2-step*f/stance;y=0
            else:
                u=(f-stance)/(1-stance);z=-step/2+step*(u*u*(3-2*u));y=lift*math.sin(math.pi*u)
            foot=bw[ids[f'Bip001 {side} Foot']][:3,3].copy();foot[2]+=z;foot[1]+=y
            ik(p,side,'leg',foot,[.35 if side=='R' else -.35,-.15,1])
            # Keep the ankle orientation close to its standing orientation while supporting weight.
            i=ids[f'Bip001 {side} Foot'];w=world(p);parent=p[i]['parent']
            p[i]['q']=(R.from_matrix(w[parent][:3,:3]/np.linalg.norm(w[parent][:3,:3],axis=0)).inv()*R.from_matrix(bw[i][:3,:3]/np.linalg.norm(bw[i][:3,:3],axis=0))*R.from_euler('x',-12*y/lift,degrees=True)).as_quat()
            arm(p,side,[(.78 if side=='R' else -.74),.29,.28+(.12 if name=='Andar' else .19)*math.sin((phase+offset)*2*math.pi)])
        ps.append(p)
    ps[-1]=copy.deepcopy(ps[0]);finish(name,list(times),ps,True)
for name,times,angles,shifts in [('Dano',[0,.08,.18,.34,.6],[0,-12,-8,3,0],[0,-.035,-.02,0,0]),('Dano2',[0,.09,.22,.40,.54,.7],[0,-23,-19,-8,4,0],[0,-.065,-.075,-.03,0,0])]:
    ps=[]
    for j,t in enumerate(times):
        p=pose();a=angles[j];rotate_world(p,'Bip001 Spine1',[a,a*.25,a*.22 if name=='Dano2' else 0]);rotate_world(p,'Bip001 Head',[-a*.4,0,-a*.15]);move_world(p,'Bip001 Pelvis',[shifts[j]*.3,shifts[j],shifts[j]])
        arm(p,'R',[.80,.28-a*.004,.33-a*.006]);arm(p,'L',[-.74,.24-a*.007,.26-a*.006]);ps.append(p)
    finish(name,times,ps)
# Diagonal chop: outside raise, leading cut, low finish, recovery.
times=[0,.14,.28,.34,.40,.50,.72,1.02,1.4]
targets=[[.8,.28,.33],[.90,.72,.25],[.92,1.16,.15],[.98,1.05,.46],[.86,.69,.73],[.63,.22,.63],[.56,.20,.43],[.72,.27,.34],[.8,.28,.33]]
ps=[]
for j,t in enumerate(times):
    p=pose();twist=[0,-8,-18,-12,12,20,10,3,0][j];lean=[0,-3,-7,-2,9,13,5,1,0][j]
    rotate_world(p,'Bip001 Spine1',[lean,twist,0]);rotate_world(p,'Bip001 Head',[-lean*.4,-twist*.65,0]);arm(p,'R',targets[j]);arm(p,'L',[-.76,.30,.25])
    shafts=[[.4,.75,.5],[.25,1,0],[.1,1,-.15],[.05,.8,.6],[-.2,.25,1],[-.25,-.35,1],[.15,.4,.9],[.3,.65,.65],[.4,.75,.5]]
    edges=[[0,-.55,.83],[0,0,1],[-.2,0,.98],[0,-.5,1],[0,-1,.25],[0,-1,-.35],[0,-.9,.4],[0,-.65,.65],[0,-.55,.83]]
    wrist(p,shafts[j],edges[j]);ps.append(p)
finish('Ataque',times,ps)
# Full spin: <= 60 degree increments avoid shortest-path cancellation in quaternion curves.
times=[0,.10,.18,.26,.34,.42,.50,.58,.65,.85,1.10,1.65]
yaws=[0,0,45,90,135,180,240,300,360,360,360,360];ps=[]
for j,t in enumerate(times):
    p=pose();extension=[0,.6,1,1,1,1,1,1,1,.7,.2,0][j]
    arm(p,'R',np.array([.8,.28,.33])*(1-extension)+np.array([.78,.77,.70])*extension)
    arm(p,'L',[-.72,.30,.22]);rotate_world(p,'Bip001 Spine1',[3*extension,0,0]);wrist(p,np.array([.4,.75,.5])*(1-extension)+np.array([.3,.1,1])*extension,np.array([0,-.55,.83])*(1-extension)+np.array([1,0,-.3])*extension);rotate_world(p,'Osso',[0,yaws[j],0]);ps.append(p)
finish('Ataque2',times,ps)
# Jaw opens before the event, remains open through release, then closes.
times=[0,.25,.55,.75,.86,.90,1.02,1.22,1.6];ps=[]
for j,t in enumerate(times):
    p=pose();jaw=[0,0,4,15,26,28,21,6,0][j];lean=[0,-3,-8,-6,3,7,5,1,0][j]
    rotate_world(p,'Bip001 Spine1',[lean,0,0]);rotate_world(p,'Bip001 Head',[-lean*.75,0,0]);rotate_world(p,'Mouth down01',[jaw,0,0]);p[ids['Belly']]['s']*=1+[0,.01,.028,.02,-.012,-.018,-.008,0,0][j];ps.append(p)
finish('Ataque3',times,ps,events=[(.90,'EventoSoproOrc')])
times=[0,.4,1.0,1.6,2.2,2.8,3.4,4];ps=[]
for j,t in enumerate(times):
    p=pose();a=[0,-12,-40,-35,10,40,18,0][j];rotate_world(p,'Bip001 Spine1',[0,a*.15,0]);rotate_world(p,'Bip001 Neck',[0,a*.25,0]);rotate_world(p,'Bip001 Head',[0,a*.6,0]);relaxed(p);ps.append(p)
finish('Alerta',times,ps)
times=[0,.22,.48,.75,1.02,1.28,1.55,1.9,2.2];ps=[]
for j,t in enumerate(times):
    p=pose();fall=[0,4,-10,-35,-65,-87,-90,-90,-90][j];down=[0,-.07,-.13,-.12,-.10,-.065,-.065,-.065,-.065][j]
    rotate_world(p,'Osso',[fall,0,0]);move_world(p,'Osso',[0,down,-.22*min(1,t/1.28)])
    if j<3:
        rotate_world(p,'Bip001 Head',[12*j,0,0])
    for side in ['R','L']:
        sign=1 if side=='R' else -1
        if j>=3:
            blend=min(1,(t-.48)/.8);w=world(p);start=w[ids[f'Bip001 {side} Hand']][:3,3]
            target=start*(1-blend)+np.array([sign*1.22,-.26,-.96])*blend
            ik(p,side,'arm',target,[sign*1.1,-.23,-.65])
            w=world(p);hand=ids[f'Bip001 {side} Hand'];finger=ids[f'Bip001 {side} Finger1']
            straighten=align(w[finger][:3,3]-w[hand][:3,3],[sign,0,0])
            rotate_world(p,f'Bip001 {side} Hand',R.from_rotvec(straighten.as_rotvec()*blend).as_euler('xyz',degrees=True))
    ps.append(p)
finish('Morto',times,ps,events=[(.75,'EventoSoltarMachadoOrc')])
(OUT/'DadosClipes.json').write_text(json.dumps(summaries,indent=2));meta(OUT/'DadosClipes.json')
# Standalone controller: OrcIA enters states explicitly; only completed attacks return to idle.
controller=['%YAML 1.1','%TAG !u! tag:unity3d.com,2011:','--- !u!91 &9100000','AnimatorController:','  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: Orc_Novas','  serializedVersion: 5','  m_AnimatorParameters: []','  m_AnimatorLayers:','  - serializedVersion: 5','    m_Name: Base Layer','    m_StateMachine: {fileID: 110700000}','    m_Mask: {fileID: 0}','    m_Motions: []','    m_Behaviours: []','    m_BlendingMode: 0','    m_SyncedLayerIndex: -1','    m_DefaultWeight: 1','    m_IKPass: 0','    m_SyncedLayerAffectsTiming: 0','    m_Controller: {fileID: 9100000}','--- !u!1107 &110700000','AnimatorStateMachine:','  serializedVersion: 6','  m_ObjectHideFlags: 1','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: Base Layer','  m_ChildStates:']
for j,s in enumerate(summaries):controller += ['  - serializedVersion: 1',f'    m_State: {{fileID: {110200000+j}}}',f'    m_Position: {{x: {250+(j%3)*240}, y: {80+(j//3)*90}, z: 0}}']
controller+=['  m_ChildStateMachines: []','  m_AnyStateTransitions: []','  m_EntryTransitions: []','  m_StateMachineTransitions: {}','  m_StateMachineBehaviours: []','  m_AnyStatePosition: {x: 0, y: 0, z: 0}','  m_EntryPosition: {x: 0, y: 80, z: 0}','  m_ExitPosition: {x: 1000, y: 80, z: 0}','  m_ParentStateMachinePosition: {x: 0, y: 0, z: 0}','  m_DefaultState: {fileID: 110200000}']
for j,s in enumerate(summaries):
    name=s['name'];tr=name.startswith('Ataque')
    controller += [f'--- !u!1102 &{110200000+j}','AnimatorState:','  serializedVersion: 6','  m_ObjectHideFlags: 1','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}',f'  m_Name: {name}','  m_Speed: 1','  m_CycleOffset: 0','  m_Transitions:'+('' if tr else ' []')]
    if tr:controller += [f'  - {{fileID: {110100000+j}}}']
    controller += ['  m_StateMachineBehaviours: []','  m_Position: {x: 50, y: 50, z: 0}','  m_IKOnFeet: 0','  m_WriteDefaultValues: 1','  m_Mirror: 0','  m_SpeedParameterActive: 0','  m_MirrorParameterActive: 0','  m_CycleOffsetParameterActive: 0','  m_TimeParameterActive: 0',f"  m_Motion: {{fileID: 7400000, guid: {meta(OUT/(name+'.anim'))}, type: 2}}",'  m_Tag: ','  m_SpeedParameter: ','  m_MirrorParameter: ','  m_CycleOffsetParameter: ','  m_TimeParameter: ']
    if tr:controller += [f'--- !u!1101 &{110100000+j}','AnimatorStateTransition:','  m_ObjectHideFlags: 1','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: ','  m_Conditions: []','  m_DstStateMachine: {fileID: 0}','  m_DstState: {fileID: 110200000}','  m_Solo: 0','  m_Mute: 0','  m_IsExit: 0','  serializedVersion: 3','  m_TransitionDuration: 0.08','  m_TransitionOffset: 0','  m_ExitTime: 1','  m_HasExitTime: 1','  m_HasFixedDuration: 1','  m_InterruptionSource: 0','  m_OrderedInterruption: 1','  m_CanTransitionToSelf: 0']
(OUT/'Orc_Novas.controller').write_text('\n'.join(controller)+'\n');meta(OUT/'Orc_Novas.controller')

profile_guid=meta(ROOT/'Assets/Script/Enemy/OrcAnimationProfile.cs')
meta(ROOT/'Assets/Script/Enemy/OrcFireballFlight.cs')
meta(ROOT/'Assets/Script/Editor/OrcAnimationWorkshop.cs')
# Variant of the existing VFX prefab: no enemy-only explosion damage or persistent fire area.
fire=(ROOT/'Assets/ARMAS/CAJADOS/Cajado de Ferro/Magias/Prefabs/Bola de Fogo.prefab').read_text(encoding='utf-8-sig')
fire=fire.replace('m_Name: Bola de Fogo','m_Name: Sopro_Orc').replace('  criarAreaDeFogoAoExplodir: 1','  criarAreaDeFogoAoExplodir: 0').replace('  velocidade: 100','  velocidade: 12').replace('  tempoMaximoDeVida: 15','  tempoMaximoDeVida: 2')
(OUT/'Sopro_Orc.prefab').write_text(fire);fire_guid=meta(OUT/'Sopro_Orc.prefab')
prefab=text.replace('  m_Name: Orc\n','  m_Name: Orc_Teste_Novas\n')
oldguid=re.search(r'guid: (\w+)',(SRC/'Orc.controller.meta').read_text())[1]
prefab=prefab.replace(oldguid,meta(OUT/'Orc_Novas.controller'))
prefab=prefab.replace('  m_CullingMode: 1','  m_CullingMode: 0')
prefab=prefab.replace('  - component: {fileID: 9590650}','  - component: {fileID: 9590650}\n  - component: {fileID: 880001}')
prefab=prefab.replace('  animacao: {fileID: 9590650}','  perfilAnimacoes: {fileID: 880001}\n  animacao: {fileID: 9590650}')
assert 'perfilAnimacoes: {fileID: 880001}' in prefab
# Socket is attached to the actual head, between the lips and just in front of the face.
mouthpoint=(bw[ids['Mouth up']][:3,3]+bw[ids['Mouth down02']][:3,3])*.5+np.array([0,0,.07])
mp=(np.linalg.inv(bw[ids['Bip001 Head']])@np.r_[mouthpoint,1])[:3]
headblock=blocks[ids['Bip001 Head']][1]
prefab=prefab.replace(headblock,headblock.replace('  m_Children:\n','  m_Children:\n  - {fileID: 880003}\n'))
prefab+='''--- !u!114 &880001
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: 169710}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {fileID: 11500000, guid: PROFILE, type: 3}
  m_Name:
  m_EditorClassIdentifier:
  boca: {fileID: 880003}
  cabeca: {fileID: HEAD}
  machado: {fileID: 7574266383128606882}
  projetil: {fileID: 1001000000000000004, guid: FIRE, type: 3}
--- !u!1 &880002
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  serializedVersion: 6
  m_Component:
  - component: {fileID: 880003}
  m_Layer: 0
  m_Name: Boca_Sopro
  m_TagString: Untagged
  m_Icon: {fileID: 0}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
--- !u!4 &880003
Transform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: 880002}
  serializedVersion: 2
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: MOUTH
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_ConstrainProportionsScale: 0
  m_Children: []
  m_Father: {fileID: HEAD}
  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}
'''.replace('PROFILE',profile_guid).replace('FIRE',fire_guid).replace('HEAD',str(ids['Bip001 Head'])).replace('MOUTH','{'+', '.join(f'{c}: {v:.8f}' for c,v in zip('xyz',mp))+'}')
(OUT/'Orc_Teste_Novas.prefab').write_text(prefab);meta(OUT/'Orc_Teste_Novas.prefab')
# Model-space matrices allow offline checks without pretending these are Unity renders.
bind=copy.deepcopy(nodes);bind[ids['Orc']]['q']=np.array([0,0,0,1]);bind[ids['Orc']]['s']=np.ones(3)
dump={'bind':{nodes[i]['name']:m.tolist() for i,m in world(bind).items()},'clips':{name:[{'time':float(t),'bones':{p[i]['name']:m.tolist() for i,m in world(p).items()}} for t,p in zip(ts,ps)] for name,(ts,ps) in allposes.items()}}
(ROOT/'CodexTemp/Orc/poses.json').write_text(json.dumps(dump))
