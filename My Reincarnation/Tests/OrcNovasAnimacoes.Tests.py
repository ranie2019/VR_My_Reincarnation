"""Offline asset checks. Run: python Tests/OrcNovasAnimacoes.Tests.py.
These checks do not replace Unity import, preview or Play Mode validation.
"""
from pathlib import Path
import re
import math
import json

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / 'Assets/INIMIGOS/Orque Chefe'
NEW = BASE / 'AnimacoesNovas'
expected = {'Parado', 'Andar', 'Correr', 'Dano', 'Dano2', 'Ataque', 'Ataque2', 'Ataque3', 'Alerta', 'Morto'}
source = (BASE / 'Orc.prefab').read_text(encoding='utf-8-sig')
prefab = (NEW / 'Orc_Teste_Novas.prefab').read_text(encoding='utf-8-sig')
controller = (NEW / 'Orc_Novas.controller').read_text()
blocks = {int(i): (int(k), s) for k, i, s in re.findall(r'--- !u!(\d+) &(-?\d+)(.*?)(?=--- !u!|\Z)', prefab, re.S)}
transforms = {}
for i, (kind, block) in blocks.items():
    if kind != 4 or 'm_Father:' not in block:
        continue
    go = int(re.search(r'm_GameObject: \{fileID: (\d+)', block)[1])
    transforms[i] = (int(re.search(r'm_Father: \{fileID: (\d+)', block)[1]), re.search(r'm_Name: ([^\n]+)', blocks[go][1])[1])

def path(i):
    parent, name = transforms[i]
    if parent == 0:
        return ''
    prefix = path(parent)
    return prefix + '/' + name if prefix else name

paths = {path(i) for i in transforms}
assert {p.stem for p in NEW.glob('*.anim')} == expected
report = {}
for file in NEW.glob('*.anim'):
    name = file.stem
    text = file.read_text()
    guid = re.search(r'guid: (\w+)', Path(str(file) + '.meta').read_text())[1]
    assert controller.count('guid: ' + guid) == 1, (name, 'controller reference')
    assert f'  m_Name: {name}\n' in controller
    duration = float(re.search(r'm_StopTime: ([^\n]+)', text)[1])
    loop = int(re.search(r'm_LoopTime: (\d)', text)[1])
    assert loop == int(name in {'Parado', 'Andar', 'Correr'})
    for curve, binding in re.findall(r'  - curve:(.*?)    path: ([^\n]*)', text, re.S):
        assert binding in paths and binding, (name, binding)
        ts = [float(t) for t in re.findall(r'        time: ([^\n]+)', curve)]
        assert all(b > a for a, b in zip(ts, ts[1:])), (name, binding, 'key order')
        assert abs(ts[0]) < 1e-6 and abs(ts[-1] - duration) < 1e-5
        vals = [[float(v) for v in re.findall(r'[xyzw]: ([-\d.e+]+)', row)] for row in re.findall(r'        value: ([^\n]+)', curve)]
        assert all(math.isfinite(v) for row in vals for v in row)
        if len(vals[0]) == 4:
            assert all(abs(sum(x*x for x in q) - 1) < 1e-5 for q in vals), (name, 'quaternion')
            assert all(sum(a*b for a,b in zip(q,r)) >= 0 for q,r in zip(vals,vals[1:])), (name, 'quaternion continuity')
        if loop:
            assert max(abs(a-b) for a,b in zip(vals[0],vals[-1])) < 1e-5, (name, 'loop seam')
        if name == 'Ataque2' and binding == 'Osso' and len(vals[0]) == 4:
            # Delta between consecutive quaternions, signed around parent Y.
            total = 0
            for a,b in zip(vals,vals[1:]):
                x,y,z,w=a; X,Y,Z,W=b
                dy = -W*y + Y*w - Z*x + X*z
                dw = W*w + X*x + Y*y + Z*z
                total += math.degrees(2*math.atan2(dy,dw))
            assert abs(total - 360) < .01, ('full turn', total)
    events = re.findall(r'functionName: (\w+)', text)
    assert events == ({'Ataque3':['EventoSoproOrc'],'Morto':['EventoSoltarMachadoOrc']}.get(name,[]))
    report[name] = {'seconds': duration, 'vector_keys': text.count('        time:'), 'loop': bool(loop), 'bindings': 'OK'}

assert report['Alerta']['seconds'] == 4
assert report['Morto']['seconds'] <= float(re.search(r'tempoParaMorrer: ([^\n]+)', prefab)[1])
assert 'm_ApplyRootMotion: 0' in prefab
assert 'perfilAnimacoes: {fileID: 880001}' in prefab
assert 'boca: {fileID: 880003}' in prefab
assert 'machado: {fileID: 7574266383128606882}' in prefab
fields = ['velocidadePatrulha','velocidadePerseguicao','tempoObservando','vidaMaxima','danoAtaque','distanciaAtaque','distanciaMinimaAtaque3','distanciaMaximaAtaque3','atrasoImpactoAtaque','atrasoImpactoAtaque2','atrasoImpactoAtaque3','cooldownAtaque','tempoParaMorrer','alcanceAtaque','raioAtaque']
for field in fields:
    assert re.search(r'^  '+field+r': (.+)$',source,re.M)[1] == re.search(r'^  '+field+r': (.+)$',prefab,re.M)[1], field
death = next(block for kind,block in blocks.values() if kind == 114 and 'perfilAnimacoes:' in block)
assert 'tempoParaMorrer: 3' in death
print(json.dumps(report, indent=2))
print('PASS: paths, references, durations, loops, quaternion continuity, 360-degree spin, events, preserved combat/patrol values.')
