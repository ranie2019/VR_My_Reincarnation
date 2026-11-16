# Orque Chefe — dez animações novas

Assets gravados em `Assets/INIMIGOS/Orque Chefe/AnimacoesNovas/`. Não precisam de um gerador para existir ou ser reproduzidos. **A importação e a reprodução dentro do Unity não foram concluídas nesta sessão**, devido ao bloqueio de licença descrito abaixo.

## Abrir e testar

1. No Project do Unity, abra `Assets/INIMIGOS/Orque Chefe/AnimacoesNovas/Orc_Teste_Novas.prefab` com duplo clique.
2. Selecione a raiz e abra **Window > Animation > Animation**. O Animator aponta para `Orc_Novas.controller`, com os dez estados nomeados como o `OrcIA` espera. Selecione cada clipe no seletor da janela Animation e use Preview/Play.
3. Para verificar IA, disparo e física da soltura, coloque esse prefab em uma **cena temporária**, com chão e um Player compatível com o projeto. Eventos com dano e soltura só atuam em execução, com o estado correspondente da IA. Não substituí o Orc da Cena Principal.
4. Opcional: **Tools > My Reincarnation > Validar animacoes novas do Orc** verifica os assets importados e exporta amostras de frente/lado para `CodexTemp/Orc/UnityPreview`. É um validador, não um gerador; não é necessário para usar os assets.

## Conteúdo

| Clipe | Duração | Loop | Chaves vetoriais/quaternion no arquivo |
|---|---:|:---:|---:|
| Parado | 5,20 s | Sim | 193 |
| Andar | 0,86 s | Sim | 310 |
| Correr | 0,52 s | Sim | 310 |
| Dano | 0,60 s | Não | 151 |
| Dano2 | 0,70 s | Não | 158 |
| Ataque | 1,40 s | Não | 179 |
| Ataque2 | 1,65 s | Não | 180 |
| Ataque3 | 1,60 s | Não | 158 |
| Alerta | 4,00 s | Não | 178 |
| Morto | 2,20 s | Não | 193 |

Uma chave de rotação contém quatro componentes; os números da tabela não são contagens de chaves escalares do Inspector. Curvas constantes têm duas chaves. A locomoção tem 17 poses por ciclo; os outros movimentos têm 5–12 poses intencionais, com tangentes suaves. Os clipes antigos tinham aproximadamente 999–6.748 chaves vetoriais por clipe. Não foi feita medição de CPU/GPU no Quest.

`Sopro_Orc.prefab` é uma cópia separada do projétil Bola de Fogo existente. Mantém seus recursos visuais e sonoros. Desativa a área persistente e o dano de explosão original; `OrcFireballFlight` resolve um único impacto no jogador, preservando a interceptação pelo escudo e o bloqueio por obstáculos. O original não foi editado.

## Inspeção do rig e autoria

Não foram encontrados `AGENTS.md` no caminho do repositório ou sob Assets; `.agents` estava vazia. Foram lidos o prefab, o controller, a IA, os dez clipes existentes, o importador do FBX e o prefab/implementação da bola de fogo. A pose inicial de Parado serviu como referência de rig e proporções; as trajetórias novas foram construídas com poses e alvos de membros próprios.

Os caminhos foram resolvidos pela hierarquia serializada do prefab, não pelo nome do FBX. Exemplos:

```text
Osso
Osso/Bip001 Pelvis/Bip001 Spine
Osso/Bip001 Pelvis/Bip001 Spine/Bip001 R Thigh/Bip001 R Calf/Bip001 R Foot
Osso/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1/Bip001 Neck/Bip001 R Clavicle/Bip001 R UpperArm/Bip001 R Forearm/Bip001 R Hand
Osso/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1/Bip001 Neck/Bip001 Head
Osso/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1/Bip001 Neck/Bip001 Head/Mouth down01
```

As coxas são filhas de Spine neste prefab. A raiz de animação é `Osso`. A raiz do prefab mantém sua escala 1,8 e a orientação original. `applyRootMotion` continua desativado. A transformação de deslocamento da IA não é animada.

A malha importada para inspeção offline contém 1.821 vértices e 3.574 triângulos, sem blend shapes. `Mouth down01` influencia 223 vértices; `Mouth down02`, 59; `Mouth up`, 88. Há, portanto, mandíbula animável. A abertura chega a 28° no evento de soltura. O ponto `Boca_Sopro` foi acrescentado sob a cabeça do prefab de teste.

`Demon Axe` é um objeto independente, instância do prefab de machado na mão direita, com MeshCollider convex. Não houve recorte da malha nem duplicação da arma. A soltura desparenta a instância existente e adiciona Rigidbody; o objeto solto é limpo seis segundos depois da destruição do orque.

## Integração e preservação

- O campo opcional `perfilAnimacoes` do OrcIA é preenchido **somente no prefab novo**. O prefab original permanece sem esse perfil e conserva o fluxo anterior.
- Andar e Correr são in-place. Os alvos de apoio foram calculados para 1,4 m/s e 2,6 m/s, respectivamente, considerando a escala 1,8. Alterar essas velocidades ou escala exige recalibrar as passadas. A ausência de deslizamento em execução ainda precisa ser verificada no Unity.
- Dano/Dano2 continuam com sorteio 50/50; não foi criada uma regra de crítico. Ambos recuperam dentro dos 0,7 s existentes.
- Ataque mantém o impacto aos 0,4 s. A mão sobe por fora, a lâmina avança no corte diagonal e a mão termina baixa e mais próxima do tronco. O punho recebeu orientação própria, além do movimento do braço.
- Ataque2 gira `Osso` 360° com incrementos de no máximo 60°. A volta alcança a frente aos 0,65 s, tempo de impacto existente; depois há recuperação. O perfil impede a IA de girar a raiz para seguir o jogador enquanto esse ataque está ativo. Dano, morte e perda do alvo ainda podem interromper ataques.
- Ataque3 usa **um AnimationEvent aos 0,90 s**. O perfil consome o evento uma vez e a IA verifica estado, visibilidade e alcance antes de disparar. O caminho antigo de dano instantâneo não é executado nesse ataque quando há perfil. Os limites de 2,5–7 m permanecem. A cabeça recebe ajuste limitado de inclinação para o alvo durante o sopro.
- Alerta dura 4 s; usa o fluxo existente de Observando para escolher o próximo ponto. A arma é mantida lateralmente abaixo dos olhos. Um jogador detectado ainda pode interromper a observação, conforme a IA original.
- Morto solta a arma aos 0,75 s, termina a queda e mantém a pose final sem loop. O estado não tem transição de saída. Os 3 s de permanência originais são suficientes para o clipe de 2,2 s; a integração também impede um prazo menor que a duração do clipe + 0,3 s.
- O Animator do prefab de teste usa Always Animate para manter as poses usadas pelos eventos mesmo fora da câmera. Esse custo ainda não foi medido no Quest.
- HP, dano, cooldown, alcance, atrasos de impacto, patrulha, recompensas e referências existentes foram conservados. O controller original não foi alterado.

Os hashes SHA-256 de 24 arquivos protegidos foram comparados ao estado inicial: todos iguais. Isso inclui os dez clipes antigos e seus GUIDs, o Orc.prefab, o Orc.controller, o FBX e a Cena Principal. Ataque, Ataque2, Morto e Cena Principal **já tinham alterações locais antes desta tarefa**; elas foram mantidas. Nenhum commit foi feito.

## O que foi validado

- Compilação completa dos scripts de jogo com o Roslyn fornecido pelo Unity 6000.3.10f1 e as referências/defines locais do projeto: sucesso; somente avisos de campos não usados em outros scripts.
- Compilação dos scripts de Editor, incluindo o validador: sucesso, sem erros.
- `python Tests/OrcNovasAnimacoes.Tests.py`: passou. Verifica dez clipes, GUIDs do controller, caminhos reais, tempos crescentes, quaternions normalizados e contínuos, fechamento dos loops, soma de 360°, eventos únicos e valores preservados de combate/patrulha.
- Reconstruções offline da malha, de frente e de lado, inspecionadas para todos os dez clipes. Foram revisados especialmente o punho/corte, a volta, a abertura da mandíbula e a queda. A altura final da queda foi ajustada para aproximar costas e mãos do plano dos pés.
- Na reconstrução do Ataque aos 0,40 s, a frente da lâmina alcança Z ≈ 1,38 em espaço do modelo; o trecho inferior do cabo alcança Z ≈ 0,67. Isso confirma a lâmina à frente nessa pose estimada, mas não certifica ausência de interseção em todos os quadros do Unity.
- `git diff --check`: apontou 175 ocorrências de espaços finais nas alterações **preexistentes da Cena Principal**, cujo hash permaneceu idêntico ao inicial. Não corrigi a cena para respeitar a preservação solicitada. O diff do OrcIA e os arquivos novos, verificados individualmente com `git diff --no-index --check`, não têm erros de whitespace. A saída global está em `diff-check.txt`.

As imagens em `PreviewsOffline/` **não são screenshots do Unity**. Foram reconstruídas a partir da malha e dos pesos importados com Blender em batch, com conversão aproximada de coordenadas. O ajuste dos ossos teve resíduo máximo de cerca de 4,1 cm no espaço de importação. As imagens são apoio para autoria; não comprovam o resultado exato do skinning do Unity nem a física do machado solto.

## O que ficou pendente no Unity

Nenhum clipe foi visualizado ou reproduzido dentro do Editor nesta sessão. Não há confirmação de importação pelo AssetDatabase nem inspeção do Console da interface. O controle do computador recusou abrir Unity com `Computer Use was not approved to use unity`. A execução batch iniciou, mas sofreu repetidos timeouts de conexão ao cliente de licenciamento e informou `'com.unity.editor.headless' was not found`; não chegou a executar o método de inspeção. O processo batch iniciado pela tarefa foi encerrado após essas falhas. O trecho de log está em `Unity-batch-log.txt`.

Faltam: confirmar importação/serialização nativa dos assets; reproduzir os dez clipes no prefab real; verificar lâmina/corpo durante toda a interpolação; verificar o giro com a IA em execução; confirmar a origem e impacto únicos do projétil com jogador, obstáculos e escudo; conferir boca e ajuste de mira em tempo real; testar a colisão do machado e o apoio do cadáver no chão; observar Console e medir desempenho no Quest.

As receitas de autoria em `Autoria/` são apenas registro técnico. Os `.anim`, `.controller`, prefabs e `.meta` já estão gravados; **não é necessário executar essas receitas para usar o pacote**.
