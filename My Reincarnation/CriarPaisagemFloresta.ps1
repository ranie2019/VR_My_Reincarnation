param([switch]$ValidarSomente)
$ErrorActionPreference = 'Stop'
$config = 'D:\UnityMCP\My_Reincarnation\.mcp.json'
if (-not (Test-Path -LiteralPath $config)) { throw "Configuracao MCP ausente: $config" }
$url = (Get-Content -LiteralPath $config -Raw | ConvertFrom-Json).mcpServers.'ai-game-developer'.url
if (-not $url) { throw 'Endereco Unity-MCP nao encontrado.' }
$headers = @{ Accept = 'application/json, text/event-stream' }
function Ler-Mcp($response) {
    $raw = [string]$response.Content
    $message = $null
    if ($raw.TrimStart().StartsWith('{')) { $message = $raw | ConvertFrom-Json }
    else {
        foreach ($line in ($raw -split "`n")) {
            if ($line.StartsWith('data: ')) {
                $item = $line.Substring(6) | ConvertFrom-Json
                if ($null -ne $item.id) { $message = $item }
            }
        }
    }
    if (-not $message) { throw "Resposta inesperada: $raw" }
    if ($message.error) { throw ($message.error | ConvertTo-Json -Depth 10) }
    return $message.result
}
$init = @{
    jsonrpc='2.0'; id=1; method='initialize'
    params=@{
        protocolVersion='2024-11-05'; capabilities=@{}
        clientInfo=@{name='FlorestaInicialCompleta';version='1.0'}
    }
} | ConvertTo-Json -Depth 10
Write-Host 'Conectando ao Unity-MCP...' -ForegroundColor Cyan
$response = Invoke-WebRequest -UseBasicParsing -Uri $url -Method Post -Headers $headers -ContentType 'application/json' -Body $init -TimeoutSec 30
$null = Ler-Mcp $response
$session = $response.Headers['Mcp-Session-Id']
if (-not $session) { throw 'Unity-MCP nao retornou a sessao.' }
$headers['Mcp-Session-Id'] = [string](@($session)[0])
$null = Invoke-WebRequest -UseBasicParsing -Uri $url -Method Post -Headers $headers -ContentType 'application/json' -Body '{"jsonrpc":"2.0","method":"notifications/initialized"}' -TimeoutSec 30

$code = @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class FlorestaCompleta
{
    const string Base="Assets/Generated/FlorestaInicial_Completa";
    const string ScenePath=Base+"/FlorestaInicial_Completa.unity";
    static readonly string[] TreePaths={
        "Assets/Natureza/Arvores/Prefabs/Arvore 1.prefab",
        "Assets/Natureza/Arvores/Prefabs/Arvore 2.prefab",
        "Assets/Natureza/Arvores/Prefabs/Arvore 3.prefab",
        "Assets/Natureza/Arvores/Prefabs/Arvore 4.prefab",
        "Assets/Natureza/Arvores/Prefabs/Arvore 6.prefab",
        "Assets/Natureza/Arvores/Prefabs/Arvore 7.prefab"};
    static readonly string[] RockPaths={
        "Assets/Natureza/Pedras Realistas/Prefabs/Rock_forest.prefab",
        "Assets/Natureza/Pedras Realistas/Prefabs/Rock_basic.prefab"};
    static readonly string[] OrePaths={
        "Assets/Natureza/Realistic Rocks/Prefabs/Metal_Rock_01.prefab",
        "Assets/Natureza/Realistic Rocks/Prefabs/Metal_Rock_02.prefab",
        "Assets/Natureza/Realistic Rocks/Prefabs/Metal_Rock_04.prefab"};
    static readonly string[] BushPaths={
        "Assets/Natureza/SimpleNaturePack/Prefabs/Bush_01.prefab",
        "Assets/Natureza/SimpleNaturePack/Prefabs/Bush_03.prefab"};
    static readonly string[] FlowerPaths={
        "Assets/Natureza/RPGPP_LT/Prefabs/Vegetation/Flowers/Tulipa Azul.prefab",
        "Assets/Natureza/RPGPP_LT/Prefabs/Vegetation/Flowers/Margarida Vermelha.prefab"};
    static readonly string[] MushroomPaths={
        "Assets/Natureza/SimpleNaturePack/Prefabs/Cogumelo 01.prefab",
        "Assets/Natureza/SimpleNaturePack/Prefabs/Cogumelo 02.prefab"};
    static readonly string[] WoodPaths={
        "Assets/Natureza/RPGPP_LT/Prefabs/Props/Wood/rpgpp_lt_log_wood_01.prefab",
        "Assets/Natureza/SimpleNaturePack/Prefabs/Stump_01.prefab"};
    static readonly string GrassPath="Assets/Natureza/Free Low Poly Nature Pack/Prefabs/PP_Grass_11.prefab";
    static Dictionary<Material,Material> materials;
    static float Rand(System.Random r,float a,float b){return a+(float)r.NextDouble()*(b-a);}
    static Terrain Original(){
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Saia do Play Mode.");
        Terrain source=null;
        foreach(var t in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            if(t.gameObject.scene.name=="Cena Principal"&&t.terrainData!=null&&
               (source==null||t.terrainData.size.x>source.terrainData.size.x))source=t;
        if(source==null)throw new Exception("Abra a Cena Principal com o terreno original.");
        return source;
    }
    static GameObject Load(string path){
        var p=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(p==null)throw new Exception("Prefab ausente: "+path);
        if(p.GetComponentsInChildren<MeshFilter>(true).Length==0)throw new Exception("Prefab sem malha: "+path);
        return p;
    }
    static string[] LayerPaths={"Assets/ProceduralTerrainPainter/_Demo/Layers/Grass.terrainlayer",
        "Assets/ProceduralTerrainPainter/_Demo/Layers/Gravel.terrainlayer",
        "Assets/ProceduralTerrainPainter/_Demo/Layers/Cliffs.terrainlayer"};
    public static string Validate(){
        var original=Original();int count=0;
        foreach(var set in new[]{TreePaths,RockPaths,OrePaths,BushPaths,FlowerPaths,MushroomPaths,WoodPaths,new[]{GrassPath}})
            foreach(var path in set){var p=Load(path);foreach(var r in p.GetComponentsInChildren<Renderer>(true))
                foreach(var m in r.sharedMaterials)if(m==null||m.shader==null||!m.shader.isSupported)
                    throw new Exception("Material ausente ou shader nao suportado: "+path);count++;}
        foreach(var path in LayerPaths){var l=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if(l==null||l.diffuseTexture==null)throw new Exception("Camada ausente: "+path);}
        float lo=999,hi=0,slope=0;
        for(int z=2;z<2000;z+=4)for(int x=2;x<2000;x+=4){float h=PaisagemAlturas.HeightAt(x,z);lo=Mathf.Min(lo,h);hi=Mathf.Max(hi,h);
            float dx=(PaisagemAlturas.HeightAt(x+1,z)-PaisagemAlturas.HeightAt(x-1,z))/2;
            float dz=(PaisagemAlturas.HeightAt(x,z+1)-PaisagemAlturas.HeightAt(x,z-1))/2;
            slope=Mathf.Max(slope,Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg);}
        if(hi>95||slope>27)throw new Exception("Alturas/inclinacoes fora do limite: altura="+hi+" inclinacao="+slope);
        return "VALIDADO (sem criacao): "+count+" prefabs, 3 camadas; alturas="+lo+".."+hi+"m; declive max="+slope+"; original="+original.name;
    }
    static Bounds BoundsOf(GameObject go){var rr=go.GetComponentsInChildren<Renderer>(true);if(rr.Length==0)throw new Exception("Visual vazio.");
        var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);return b;}
    static Material MaterialCopy(Material m){if(materials.ContainsKey(m))return materials[m];
        var copy=new Material(m);copy.name=m.name+"_Floresta";copy.enableInstancing=true;
        AssetDatabase.CreateAsset(copy,Base+"/Materiais/Mat_"+materials.Count.ToString("000")+".mat");materials[m]=copy;return copy;}
    // Build graphics-only prefabs. Never instantiate gameplay scripts from source assets.
    static GameObject Visual(string path,string name,bool tree,bool collision){
        var source=Load(path);var root=new GameObject(name);
        try{
            var allowed=new HashSet<Renderer>();var excluded=new HashSet<Renderer>();
            foreach(var group in source.GetComponentsInChildren<LODGroup>(true)){
                var lods=group.GetLODs();if(lods.Length==0)continue;
                foreach(var r in lods[0].renderers)if(r!=null)allowed.Add(r);
                for(int i=1;i<lods.Length;i++)foreach(var r in lods[i].renderers)if(r!=null)excluded.Add(r);}
            foreach(var mf in source.GetComponentsInChildren<MeshFilter>(true)){
                var renderer=mf.GetComponent<MeshRenderer>();if(renderer==null||mf.sharedMesh==null)continue;
                if(excluded.Contains(renderer)&&!allowed.Contains(renderer))continue;
                var child=new GameObject(mf.name);child.transform.SetParent(root.transform,false);
                child.transform.localPosition=source.transform.InverseTransformPoint(mf.transform.position);
                child.transform.localRotation=Quaternion.Inverse(source.transform.rotation)*mf.transform.rotation;
                var ss=source.transform.lossyScale;var ms=mf.transform.lossyScale;
                child.transform.localScale=new Vector3(ms.x/ss.x,ms.y/ss.y,ms.z/ss.z);
                child.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;
                var mr=child.AddComponent<MeshRenderer>();var mats=renderer.sharedMaterials;for(int i=0;i<mats.Length;i++)mats[i]=MaterialCopy(mats[i]);mr.sharedMaterials=mats;
                if(collision&&!tree)child.AddComponent<MeshCollider>().sharedMesh=mf.sharedMesh;
            }
            var bounds=BoundsOf(root);float factor=tree?10/Mathf.Max(.1f,bounds.size.y):1;
            foreach(Transform c in root.transform){c.localPosition=(c.localPosition-Vector3.up*bounds.min.y)*factor;c.localScale*=factor;}
            if(tree){var col=root.AddComponent<CapsuleCollider>();col.height=4;col.radius=.26f;col.center=new Vector3(0,2,0);}
            var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(tree ? .012f : .022f,root.GetComponentsInChildren<Renderer>())});lod.RecalculateBounds();
            string asset=Base+"/Prefabs/"+name+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(root,asset);
            if(prefab==null)throw new Exception("Falha ao salvar "+asset);return prefab;
        }finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static GameObject[] Variants(string[] paths,string prefix,bool tree=false,bool collider=false){var a=new GameObject[paths.Length];
        for(int i=0;i<a.Length;i++)a[i]=Visual(paths[i],prefix+"_"+i,tree,collider);return a;}
    static GameObject GrassVisual(){
        var source=Load(GrassPath);var mf=source.GetComponentInChildren<MeshFilter>();var renderer=mf.GetComponent<MeshRenderer>();
        var go=new GameObject("Capim");try{go.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;
            var mr=go.AddComponent<MeshRenderer>();mr.sharedMaterial=MaterialCopy(renderer.sharedMaterial);
            return PrefabUtility.SaveAsPrefabAsset(go,Base+"/Prefabs/Capim.prefab");
        }finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    static float Road(float x,float z){float best=9999;Vector2 p=new Vector2(x,z);var nodes=PaisagemAlturas.Route;var links=PaisagemAlturas.Links;
        for(int i=0;i<links.GetLength(0);i++){var a=nodes[links[i,0]];var b=nodes[links[i,1]];Vector2 aa=new Vector2(a.x,a.z),ab=new Vector2(b.x-a.x,b.z-a.z);
            float t=Mathf.Clamp01(Vector2.Dot(p-aa,ab)/ab.sqrMagnitude);best=Mathf.Min(best,Vector2.Distance(p,aa+t*ab));}return best;}
    static float City(float x,float z){float dx=Mathf.Max(0,Mathf.Abs(x-390)-180),dz=Mathf.Max(0,Mathf.Abs(z-420)-150);return Mathf.Sqrt(dx*dx+dz*dz);}
    static bool Clearing(float x,float z){for(int i=2;i<PaisagemAlturas.Route.Length;i++){var n=PaisagemAlturas.Route[i];if(Vector2.Distance(new Vector2(x,z),new Vector2(n.x,n.z))<38)return true;}return false;}
    static bool Allowed(float x,float z,float margin){return x>25&&z>25&&x<1975&&z<1975&&City(x,z)>margin&&Road(x,z)>16&& !Clearing(x,z);}
    static float Forest(float x,float z){float n=Mathf.PerlinNoise(x/230+8,z/230+19);float far=Mathf.Clamp01((Vector2.Distance(new Vector2(x,z),new Vector2(390,420))-240)/500);
        return Mathf.Clamp01((n-.25f)*1.8f)*Mathf.Lerp(.22f,1,far);}
    static Transform Group(string name,Transform root){var g=new GameObject(name);g.transform.SetParent(root,false);return g.transform;}
    static readonly Dictionary<long,List<Vector3>> occupied=new Dictionary<long,List<Vector3>>();
    static long Cell(int x,int z){return ((long)x<<32)^(uint)z;}
    static bool Reserve(float x,float z,float radius){int cx=Mathf.FloorToInt(x/24),cz=Mathf.FloorToInt(z/24);
        for(int j=cz-1;j<=cz+1;j++)for(int i=cx-1;i<=cx+1;i++){List<Vector3> list;if(!occupied.TryGetValue(Cell(i,j),out list))continue;
            foreach(var p in list)if(Vector2.Distance(new Vector2(x,z),new Vector2(p.x,p.z))<radius+p.y)return false;}
        long key=Cell(cx,cz);if(!occupied.ContainsKey(key))occupied[key]=new List<Vector3>();occupied[key].Add(new Vector3(x,radius,z));return true;}
    static void Place(GameObject prefab,Transform parent,Terrain terrain,float x,float z,float width,System.Random rng){
        var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent.gameObject.scene);go.transform.SetParent(parent,false);
        var b=BoundsOf(go);float factor=width/Mathf.Max(.1f,Mathf.Max(b.size.x,b.size.z));go.transform.localScale=Vector3.one*factor;
        go.transform.rotation=Quaternion.Euler(0,Rand(rng,0,360),0);
        Vector3 p=terrain.transform.position+new Vector3(x,0,z);p.y=terrain.SampleHeight(p)+terrain.transform.position.y;
        go.transform.position=p;var bounds=BoundsOf(go);go.transform.position+=Vector3.up*(p.y-bounds.min.y-.035f);
        go.isStatic=true;
    }
    static int Scatter(string name,GameObject[] prefabs,int count,float minSize,float maxSize,Terrain terrain,Transform root,System.Random rng,int kind){
        var parent=Group(name,root);int placed=0;Vector2[] deposits={new Vector2(1480,1300),new Vector2(1640,790),new Vector2(750,1470)};
        for(int attempt=0;attempt<count*40&&placed<count;attempt++){
            float x=Rand(rng,30,1970),z=Rand(rng,30,1970);
            if(kind==2){var c=deposits[attempt%3];x=c.x+Rand(rng,-100,100);z=c.y+Rand(rng,-100,100);}
            if(!Allowed(x,z,35)||terrain.terrainData.GetSteepness(x/2000,z/2000)>22)continue;
            if(kind==1&&rng.NextDouble()>Forest(x,z))continue;
            float size=Rand(rng,minSize,maxSize);if(!Reserve(x,z,size*.55f))continue;
            Place(prefabs[rng.Next(prefabs.Length)],parent,terrain,x,z,size,rng);placed++;
        }return placed;
    }
    public static string Run(){
        var source=Original();
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)!=null){var scene=SceneManager.GetSceneByPath(ScenePath);
            if(!scene.IsValid()||!scene.isLoaded)scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            foreach(var root in scene.GetRootGameObjects()){var t=root.GetComponentInChildren<Terrain>();if(t!=null){Selection.activeGameObject=t.gameObject;if(SceneView.lastActiveSceneView!=null)SceneView.lastActiveSceneView.FrameSelected();}}
            return "Cena completa ja existe e foi aberta, sem duplicar: "+ScenePath;}
        Validate();
        if(AssetDatabase.IsValidFolder(Base))throw new Exception("Pasta de uma tentativa anterior existe. Nada foi apagado. Inspecione: "+Base);
        bool dirtyBefore=source.gameObject.scene.isDirty;var previous=SceneManager.GetActiveScene();
        var stopwatch=System.Diagnostics.Stopwatch.StartNew();
        try{
            if(!AssetDatabase.IsValidFolder("Assets/Generated"))AssetDatabase.CreateFolder("Assets","Generated");
            AssetDatabase.CreateFolder("Assets/Generated","FlorestaInicial_Completa");
            foreach(string sub in new[]{"Prefabs","Materiais","Camadas"})AssetDatabase.CreateFolder(Base,sub);
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            materials=new Dictionary<Material,Material>();occupied.Clear();
            var root=new GameObject("FLORESTA_INICIAL_COMPLETA");
            var data=new TerrainData();data.name="FlorestaInicial_2000x2000";data.heightmapResolution=1025;data.size=new Vector3(2000,100,2000);
            data.alphamapResolution=512;data.baseMapResolution=1024;var heights=new float[1025,1025];
            for(int z=0;z<1025;z++)for(int x=0;x<1025;x++)heights[z,x]=PaisagemAlturas.HeightAt(x*2000f/1024,z*2000f/1024)/100;
            data.SetHeights(0,0,heights);AssetDatabase.CreateAsset(data,Base+"/TerrainData.asset");
            var terrainGO=Terrain.CreateTerrainGameObject(data);terrainGO.name="FlorestaInicial_2000x2000";terrainGO.transform.SetParent(root.transform);
            Vector3 origin=source.transform.position;origin.x+=source.terrainData.size.x+40;
            // Move past any other loaded terrains to avoid placing a copy over them.
            bool conflict=true;while(conflict){conflict=false;foreach(var other in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)){
                if(other.gameObject==terrainGO||other==source)continue;var op=other.transform.position;var os=other.terrainData.size;
                if(origin.x<op.x+os.x+20&&origin.x+2000>op.x-20&&origin.z<op.z+os.z&&origin.z+2000>op.z){origin.x=op.x+os.x+40;conflict=true;}}}
            terrainGO.transform.position=origin;var terrain=terrainGO.GetComponent<Terrain>();terrain.materialTemplate=source.materialTemplate;
            terrain.allowAutoConnect=false;terrain.groupingID=202611;terrain.drawInstanced=true;terrain.heightmapPixelError=5;
            terrain.treeDistance=400;terrain.treeBillboardDistance=80;terrain.treeMaximumFullLODCount=120;terrain.detailObjectDistance=65;terrain.detailObjectDensity=.65f;
            var layers=new TerrainLayer[3];for(int i=0;i<3;i++){layers[i]=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerPaths[i]));
                layers[i].tileSize=new Vector2(i==2?14:9,i==2?14:9);AssetDatabase.CreateAsset(layers[i],Base+"/Camadas/Camada_"+i+".terrainlayer");}
            data.terrainLayers=layers;var paint=new float[512,512,3];
            for(int z=0;z<512;z++)for(int x=0;x<512;x++){float px=x*2000f/511,pz=z*2000f/511;
                float road=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(5,11,Road(px,pz)));
                float city=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,20,City(px,pz)));
                float dirt=Mathf.Max(road*.96f,city*.5f);dirt=Mathf.Max(dirt,Forest(px,pz)*.24f);
                float rock=Mathf.Clamp01((data.GetSteepness(px/2000,pz/2000)-9)/16)*(1-dirt)*.85f;
                paint[z,x,0]=1-dirt-rock;paint[z,x,1]=dirt;paint[z,x,2]=rock;}
            data.SetAlphamaps(0,0,paint);
            var trees=Variants(TreePaths,"Arvore",true,true);var prototypes=new TreePrototype[trees.Length];for(int i=0;i<trees.Length;i++)prototypes[i]=new TreePrototype{prefab=trees[i]};
            data.treePrototypes=prototypes;var rng=new System.Random(17112026);var instances=new List<TreeInstance>();
            for(float z=30;z<1970;z+=18)for(float x=30;x<1970;x+=18){float px=x+Rand(rng,-6,6),pz=z+Rand(rng,-6,6);
                if(!Allowed(px,pz,65)||Road(px,pz)<23||rng.NextDouble()>Forest(px,pz)*.95f||data.GetSteepness(px/2000,pz/2000)>23)continue;
                if(!Reserve(px,pz,2.2f))continue;float scale=Rand(rng,.8f,1.35f);
                instances.Add(new TreeInstance{position=new Vector3(px/2000,0,pz/2000),prototypeIndex=rng.Next(trees.Length),widthScale=scale,heightScale=scale,
                    rotation=Rand(rng,0,Mathf.PI*2),color=Color.white,lightmapColor=Color.white});}
            data.SetTreeInstances(instances.ToArray(),true);
            var report=new StringBuilder();report.AppendLine("Arvores: "+instances.Count);
            report.AppendLine("Rochas: "+Scatter("Rochas",Variants(RockPaths,"Rocha",false,true),260,1.8f,5,terrain,root.transform,rng,0));
            report.AppendLine("Minerios visuais: "+Scatter("Jazidas",Variants(OrePaths,"Minerio",false,true),72,1.8f,3.5f,terrain,root.transform,rng,2));
            report.AppendLine("Arbustos: "+Scatter("Arbustos",Variants(BushPaths,"Arbusto"),480,.8f,2,terrain,root.transform,rng,1));
            report.AppendLine("Flores: "+Scatter("Flores",Variants(FlowerPaths,"Flor"),300,.35f,.85f,terrain,root.transform,rng,0));
            report.AppendLine("Cogumelos: "+Scatter("Cogumelos",Variants(MushroomPaths,"Cogumelo"),160,.22f,.5f,terrain,root.transform,rng,1));
            report.AppendLine("Troncos e tocos: "+Scatter("MadeiraCaida",Variants(WoodPaths,"Tronco",false,true),110,.8f,2.4f,terrain,root.transform,rng,1));
            // Native terrain detail rendering, not thousands of grass GameObjects.
            var grass=GrassVisual();
            var detail=new DetailPrototype{prototype=grass,usePrototypeMesh=true,renderMode=DetailRenderMode.VertexLit,useInstancing=true,
                minWidth=.7f,maxWidth=1.3f,minHeight=.7f,maxHeight=1.4f,noiseSpread=.2f,healthyColor=Color.white,dryColor=Color.white};
            data.detailPrototypes=new[]{detail};data.SetDetailResolution(512,16);var density=new int[512,512];
            for(int z=0;z<512;z++)for(int x=0;x<512;x++){float px=x*2000f/511,pz=z*2000f/511;
                if(Allowed(px,pz,20)&&data.GetSteepness(px/2000,pz/2000)<18&&Mathf.PerlinNoise(px/55+32,pz/55+17)>.5f&&rng.NextDouble()<.32)density[z,x]=1;}
            data.SetDetailLayer(0,0,0,density);
            var markers=Group("Planejamento_Cidade_Clareiras",root.transform);
            for(int i=1;i<PaisagemAlturas.Route.Length;i++){var n=PaisagemAlturas.Route[i];var marker=new GameObject(i==1?"CIDADE_PLANA_360x300":"Clareira_"+i);marker.transform.SetParent(markers);marker.transform.position=origin+new Vector3(n.x,data.GetInterpolatedHeight(n.x/2000,n.z/2000),n.z);}
            terrain.Flush();EditorUtility.SetDirty(data);AssetDatabase.SaveAssetIfDirty(data);
            if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new Exception("Falha ao salvar cena nova.");
            Selection.activeGameObject=terrainGO;if(SceneView.lastActiveSceneView!=null)SceneView.lastActiveSceneView.FrameSelected();
            return "CRIADO E SALVO: "+ScenePath+"\n2000x2000m; cidade plana 360x300m; relevo, trilhas, florestas e recursos visuais.\n"+report+
                "Posicao="+origin+"\nCena original nao salva. Dirty antes/depois="+dirtyBefore+"/"+source.gameObject.scene.isDirty+"\nSegundos="+stopwatch.Elapsed.TotalSeconds;
        }finally{EditorUtility.ClearProgressBar();if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);}
    }
}

public static class PaisagemAlturas
{
    const string TargetPath = "Assets/Generated/Terreno02_Base/TerrainData.asset";
    static readonly Vector2 City = new Vector2(390,420);
    public static readonly Vector3[] Route = {
        new Vector3(20,10,420), new Vector3(390,10,420),
        new Vector3(820,17,690), new Vector3(1090,24,1090),
        new Vector3(1450,42,1410), new Vector3(1580,23,690),
        new Vector3(620,24,1330)
    };
    public static readonly int[,] Links = {{0,1},{1,2},{2,3},{3,4},{2,5},{5,4},{3,6},{6,1}};
    static float Smooth(float a,float b,float x) { float t=Mathf.InverseLerp(a,b,x);return t*t*(3-2*t); }
    static float Hill(float x,float z,float cx,float cz,float rx,float rz,float h) {
        float a=(x-cx)/rx,b=(z-cz)/rz;return h*Mathf.Exp(-(a*a+b*b));
    }
    static float Raw(float x,float z) {
        float h=11+3*Mathf.PerlinNoise(23+x/280f,41+z/280f);
        h+=1.2f*Mathf.PerlinNoise(7+x/95f,18+z/95f);
        // West forest foothills, broad playable domes.
        h+=Hill(x,z,320,1190,220,260,17);
        h+=Hill(x,z,660,1660,240,200,30);
        h+=Hill(x,z,210,1720,190,230,24);
        // Northern ridge: asymmetric rounded summits with saddles.
        h+=Hill(x,z,1060,1740,230,180,35);
        h+=Hill(x,z,1390,1750,190,220,46);
        h+=Hill(x,z,1680,1630,180,220,52);
        h+=Hill(x,z,1780,1230,190,210,45);
        h+=Hill(x,z,1850,800,190,240,28);
        // A few smaller crests give readable silhouettes.
        h+=Hill(x,z,1420,1830,100,115,16);
        h+=Hill(x,z,1730,1670,110,115,16);
        h+=Hill(x,z,1800,1220,100,130,13);
        // Southern foothills and a low central woodland rise.
        h+=Hill(x,z,1280,330,260,180,18);
        h+=Hill(x,z,1480,970,180,180,18);
        h+=Hill(x,z,740,990,180,220,12);
        // Open valley has a shallow, gently winding depression.
        float valleyX=950+130*Mathf.Sin(z/380f);
        h-=Hill(x,z,valleyX,900,160,520,4);
        return h;
    }
    public static float HeightAt(float x,float z) {
        float h=Raw(x,z),weightSum=0,weightedHeight=0,influence=0;
        Vector2 p=new Vector2(x,z);
        for(int i=0;i<Links.GetLength(0);i++) {
            var a=Route[Links[i,0]];var b=Route[Links[i,1]];
            Vector2 aa=new Vector2(a.x,a.z),bb=new Vector2(b.x,b.z),ab=bb-aa;
            float t=Mathf.Clamp01(Vector2.Dot(p-aa,ab)/ab.sqrMagnitude);
            float d=Vector2.Distance(p,aa+ab*t);
            float w=1-Smooth(14,145,d);
            influence=Mathf.Max(influence,w);
            w=w*w*w*w;
            weightSum+=w;weightedHeight+=w*Mathf.Lerp(a.y,b.y,t);
        }
        // These are sculpted corridors, not painted roads.
        if(weightSum>0f)h=Mathf.Lerp(h,weightedHeight/weightSum,influence);
        // Combat/rest clearings at junctions, with soft transitions.
        for(int i=2;i<Route.Length;i++) {
            var n=Route[i];float d=Vector2.Distance(p,new Vector2(n.x,n.z));
            h=Mathf.Lerp(n.y,h,Smooth(32,130,d));
        }
        // Flat 360 x 300 m starting town, surrounded by a broad apron.
        float dx=Mathf.Max(Mathf.Abs(x-City.x)-180,0);
        float dz=Mathf.Max(Mathf.Abs(z-City.y)-150,0);
        h=Mathf.Lerp(10,h,Smooth(0,120,Mathf.Sqrt(dx*dx+dz*dz)));
        return h;
    }
}

'@

$method = 'Run'
if ($ValidarSomente) { $method = 'Validate' }
$body = @{
    jsonrpc='2.0'; id=2; method='tools/call'
    params=@{
        name='script-execute'
        arguments=@{csharpCode=$code;className='FlorestaCompleta';methodName=$method;timeout=280}
    }
} | ConvertTo-Json -Depth 12
Write-Host 'Aguarde o Unity concluir. Nao execute outra copia enquanto estiver processando.' -ForegroundColor Cyan
try {
    $response = Invoke-WebRequest -UseBasicParsing -Uri $url -Method Post -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 330
} catch {
    Write-Host 'A resposta nao chegou. Confira o Unity antes de repetir: ele pode ainda estar processando.' -ForegroundColor Yellow
    throw
}
$result = Ler-Mcp $response
foreach ($item in $result.content) { if ($item.type -eq 'text') { Write-Host $item.text } }
if ($result.isError) { throw 'Unity-MCP informou erro. Nenhum arquivo anterior foi apagado. Confira a mensagem acima.' }
Write-Host 'Concluido. Confira o resultado acima.' -ForegroundColor Green
