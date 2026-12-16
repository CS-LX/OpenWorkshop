using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using OpenWorkshop;
using RecipaediaEX;
using SCIENEW;
using SCIENEW.RecipaediaEX.Loaders.Readers;
using SCIENEW.RecipaediaEX.Recipes;
using SCIENEW.VoltNet;

string root = args[0], package = args[1], output = args[2];
bool done = false;
Window.Frame += () => {
    if (done) return;
    done = true;
    try { Verify(); }
    catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
    finally { Window.Close(); }
};
Window.Run(64, 64, WindowMode.Fixed, "Workshop asset verification");

void Verify() {
    ContentManager.Initialize();
    new SurvivalCraftModEntity().CombineContent();
    var languages = new[] { "zh-CN", "en-US" }.ToDictionary(l => l,
        l => ContentManager.Get<JsonDocument>("Lang/" + l).RootElement.GetRawText());
    string industrial = Path.Combine(root, "SCIENEW", "Assets");
    foreach (string path in Directory.EnumerateFiles(industrial, "*", SearchOption.AllDirectories)) {
        var file = new ContentInfo(Path.GetRelativePath(industrial, path).Replace('\\', '/'));
        file.SetContentStream(new MemoryStream(File.ReadAllBytes(path)));
        ContentManager.Add(file);
    }
    using var zip = Game.ZipArchive.Open(File.OpenRead(package));
    var mod = new ModEntity(zip);
    mod.CombineContent();
    mod.Loader = new WorkshopLoader { Entity = mod };
    mod.Loader.__ModInitialize();
    void Read(string path, Action<Stream> act) {
        bool ok = false;
        mod.GetFile(path, stream => { act(stream); ok = true; });
        if (!ok) throw new InvalidDataException("Could not decode " + path);
    }
    LanguageControl.CurrentLanguageName = "zh-CN";
    LanguageControl.jsonNode = JsonNode.Parse(languages["zh-CN"]);
    LanguageControl.englishJsonNode = JsonNode.Parse(languages["en-US"]);
    using (var lang = File.OpenRead(Path.Combine(industrial, "Lang/zh-CN.json"))) LanguageControl.loadJson(lang);
    Read("Assets/Lang/zh-CN.json", stream => LanguageControl.loadJson(stream));
    Read("Assets/Lang/en-US.json", stream => LanguageControl.LoadEnglishJson(stream));
    LightingManager.Initialize();
    TextureAtlasManager.Initialize();
    BlocksTexturesManager.Initialize();
    BlocksManager.CalculateSlotTexCoordTables();
    for (int i = 0; i < BlocksManager.Blocks.Length; i++)
        BlocksManager.Blocks[i] = new AirBlock { BlockIndex = i, IsTransparent = true };
    void Register(Block block, int index) {
        block.BlockIndex = index;
        BlocksManager.Blocks[index] = block;
        BlocksManager.BlockNameToIndex[block.GetType().Name] = index;
        BlocksManager.BlockTypeToIndex[block.GetType()] = index;
    }
    foreach (Type type in typeof(Block).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Block)) && !t.IsAbstract)) {
        if (type.GetField("Index", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is int i &&
            i >= 0 && i < BlocksManager.Blocks.Length) Register((Block)Activator.CreateInstance(type)!, i);
    }
    BlocksManager.LoadBlocksData(ContentManager.Get<string>("BlocksData"));
    foreach (int i in new[] { AirBlock.Index, ShadowBlock.Index, GraniteBlock.Index, StoneBrickBlock.Index, BasaltBlock.Index, PlanksBlock.Index, ChestBlock.Index, CopperIngotBlock.Index, IronIngotBlock.Index })
        BlocksManager.Blocks[i].Initialize();
    Register(new BaseDeviceBlock(), BaseDeviceBlock.Index);
    Register(new BaseDamageableItemBlock(), BaseDamageableItemBlock.Index);
    Register(new BaseNormalBlock(), BaseNormalBlock.Index);
    Register(new BaseItemBlock(), BaseItemBlock.Index);
    WorkshopBlock block = new();
    Register(block, WorkshopBlock.Index);
    Read("OpenWorkshop.csv", stream => BlocksManager.LoadBlocksData(new StreamReader(stream).ReadToEnd()));
    block.Initialize();
    if (block.Behaviors != "WorkshopBlockBehavior" || block.GetCreativeValues().Count() != 9)
        throw new Exception("Missing block registrations");
    XElement database = new(ContentManager.Get<XElement>("Database"));
    Read("OpenWorkshop.xdb", stream => ModsManager.CombineDataBase(database, stream, "OpenWorkshop"));
    DatabaseManager.LoadDataBaseFromXml(database);
    Console.WriteLine("PASS packaged model, textures, CSV, database and nine block variants");
    SolarPanelTextureManager.Init(); LEDScreenTextureManager.Init(); WireDrawingManager.Init();
    ItemsBlockManager.Init(); NormalBlockManager.Init(); DevicesBlockManager.Init(); DamageableItemManager.Init();
    typeof(IndustrialModLoader).GetMethod("InitializeBlockTextures", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    References();
    FluidsManager.Init();
    XElement xml = null!;
    Read("OpenWorkshop.ier", stream => xml = XElement.Load(stream));
    var reader = new FormattedRecipeReader();
    var results = xml.Elements().Select(e => ((IECraftingRecipe)reader.Decode(e)!).ResultValue).ToArray();
    if (!results.SequenceEqual(block.GetCreativeValues())) throw new Exception("Recipe results do not match creative variants.");
    var plate = (PlateItem)ItemsBlockManager.GetItem("SteelPlate");
    var powder = (OrePowderItem)ItemsBlockManager.GetItem("IronOrePowder");
    RecipaediaEXManager.Recipes.AddRange(plate.GetProceduralRecipes());
    RecipaediaEXManager.Recipes.AddRange(((PlateItem)ItemsBlockManager.GetItem("CopperPlate")).GetProceduralRecipes());
    RecipaediaEXManager.Recipes.AddRange(powder.GetProceduralRecipes());
    int steel = ItemsBlockManager.GetItemID("SteelIngot");
    int ore = ItemsBlockManager.GetItemIdByMaterial<OreChunkItem>(Materials.Iron);
    if (WorkshopWorld.Lookup(Part.Platen, steel) != new FormingJob(ItemsBlockManager.GetItemID(plate), 1, 2) ||
        WorkshopWorld.Lookup(Part.Breaker, ore) != new FormingJob(ItemsBlockManager.GetItemID(powder), 2, 3))
        throw new Exception("IE2 production match failed.");
    Console.WriteLine("PASS 9 crafting recipes, SteelIngot -> SteelPlate, iron ore -> 2 IronOrePowder");
    Render(block, steel);
}

void References() {
    int[] vanilla = [ChestBlock.Index, IronBlock.Index, FurnaceBlock.Index, DispenserBlock.Index,
        PistonBlock.Index, IronFenceBlock.Index, IronLadderBlock.Index, IronDoorBlock.Index];
    string[] industrial = ["PresserDevice", "KibblerDevice", "MachineToolDevice", "SteamEngineDevice",
        "StirlingEngineDevice", "IronChestDevice", "SteelChestDevice", "AdvancedCrusherDevice",
        "InserterDevice", "IronFurnaceDevice", "SifterDevice", "AirBlowerDevice"];
    foreach (var i in vanilla.Skip(1)) BlocksManager.Blocks[i].Initialize();
    var blocks = vanilla.Select(i => Terrain.MakeBlockValue(i)).Concat(
        industrial.Select(id => DevicesBlockManager.GetDeviceValue(id,0))).Concat(
        BlocksManager.Blocks[WorkshopBlock.Index].GetCreativeValues()).ToArray();
    using var target = new RenderTarget2D(256,256,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
    var renderer = new PrimitivesRenderer3D();
    foreach (var (value,i) in blocks.Select((v,i) => (v,i))) {
        Display.RenderTarget = target;
        Display.Viewport = new(0,0,256,256);
        Display.ScissorRectangle = new(0,0,256,256);
        Display.Clear(new Color(42,47,51), 1, 0);
        var env = new DrawBlockEnvironmentData {
            Light = 15, DrawBlockMode = DrawBlockMode.UI,
            ViewProjectionMatrix = Matrix.CreateLookAt(new(3,2.4f,3), Vector3.Zero, Vector3.UnitY) *
                Matrix.CreateOrthographic(1.95f,1.95f,-10,10)
        };
        var block = BlocksManager.Blocks[Terrain.ExtractContents(value)];
        Matrix matrix = Matrix.Identity;
        block.DrawBlock(renderer, value, Color.White, block.GetIconViewScale(value,env), ref matrix, env);
        renderer.Flush(Matrix.Identity);
        RenderTarget2D.Save(target, Path.Combine(output,$"ref-{i:00}.png"), ImageFileFormat.Png, true);
    }
    Display.RenderTarget = null;
    Console.WriteLine("PASS rendered 8 Survivalcraft, 12 IE2 and 9 workshop references");
}

void Render(WorkshopBlock block, int stock) {
    var world = new Demo(stock);
    var line = new WorkshopLine(world);
    void Add(Part kind, int x, int z, int face = 0) => line.Add(new Station(new Point3(8+x, 8, 8+z), kind, face));
    Add(Part.Drive, -2, -1, 1);
    Add(Part.Shaft, -2, 0);
    Add(Part.Ram, -1, 0, 1);
    Add(Part.Platen, 0, 0);
    Add(Part.Feeder, 0, -1);
    Add(Part.Junction, 0, 1);
    line.At(new(8,8,9))!.Mirrored = true;
    line.At(new(8,8,9))!.Sample = ItemsBlockManager.GetItemID("CopperPlate");
    Add(Part.Roller, -1, 1, 3);
    Add(Part.Belt, 0, 2);
    using var terrain = new Terrain();
    terrain.AllocateChunk(0, 0).State = TerrainChunkState.Valid;
    var subsystem = new SubsystemTerrain { Terrain = terrain };
    var generator = new BlockGeometryGenerator(terrain, subsystem, null, null, null, null);
    for (int x = 2; x < 14; x++)
        for (int y = 5; y < 13; y++)
            for (int z = 2; z < 14; z++)
                terrain.SetCellValueFast(x, y, z, Terrain.MakeBlockValue(0, 15, 0));
    foreach (var s in line.Stations)
        terrain.SetCellValueFast(s.Position.X,8,s.Position.Z,Terrain.ReplaceLight(WorkshopBlock.Make(s.Kind,s.Face),15));
    foreach (int value in block.GetCreativeValues()) {
        for (int face = 0; face < 4; face++) {
            using var geometry = new TerrainGeometry(WorkshopMeshes.Skin);
            block.GenerateTerrainVertices(generator, geometry, WorkshopBlock.Make(WorkshopBlock.Kind(value),face), 8, 8, 8);
            if (geometry.Subsets.Sum(s => s.Vertices.Count) < 100) throw new Exception("Empty terrain body");
        }
    }
    Console.WriteLine("PASS terrain meshing at all 36 orientations");
    const int w = 960, h = 640;
    using var target = new RenderTarget2D(w, h, 1, ColorFormat.Rgba8888, DepthFormat.Depth24Stencil8);
    Display.RenderTarget = target;
    Display.Viewport = new(0,0,w,h);
    Display.ScissorRectangle = new(0,0,w,h);
    var batch = new PrimitivesRenderer3D();
    var env = new DrawBlockEnvironmentData { Light = 15, Humidity = 8, Temperature = 12 };
    Vector3 center = new(7.6f,8.44f,9f), eye = new(8,6.5f,2.7f);
    Matrix camera = Matrix.CreateLookAt(center + eye, center, Vector3.UnitY) * Matrix.CreateOrthographic(7.58f, 7.58f*h/w, -20, 20);
    env.BillboardDirection = -Vector3.Normalize(eye);
    var poses = new List<Pose>();
    for (int t = 0; t < 150; t++) line.Advance(WorkshopLine.Step);
    Vector3[] viewpoints = [new(9.8f, 8 + 1.77f*.875f, 10.42f), new(11.4f, 8 + 1.77f*.875f, 12.26f),
        new(9.16f, 8 + 1.77f*.875f, 9.26f), new(11.18f,8+1.77f*.875f,9f)];
    const int sequenceFrames = 288;
    for (int frame = 0; frame < sequenceFrames+viewpoints.Length; frame++) {
        if (frame == 97) {
            // Exercise the same nested ValuesDictionary XML conversion used by a saved world.
            var data = new TemplatesDatabase.ValuesDictionary();
            WorkshopState.Write(data, line.Stations);
            var xml = new XElement("Values");
            data.Save(xml);
            var loaded = new TemplatesDatabase.ValuesDictionary();
            loaded.ApplyOverrides(XElement.Parse(xml.ToString()));
            var resumed = new WorkshopLine(world);
            foreach (var s in WorkshopState.Read(loaded)) resumed.Add(s);
            if (resumed.Stations.Count() != line.Stations.Count()) throw new Exception("Station lost during XML save");
            line = resumed;
            Console.WriteLine("PASS host XML save and restore during active production");
        }
        line.Advance(WorkshopLine.Step);
        line.Advance(WorkshopLine.Step);
        Display.Clear(new Color(42, 55, 66), 1, 0);
        void DrawSceneBlock(int value, float x, float y, float z, Color tint) {
            var m = Matrix.CreateTranslation(x+.5f,y+.5f,z+.5f);
            BlocksManager.Blocks[Terrain.ExtractContents(value)].DrawBlock(batch,value,tint,1,ref m,env);
        }
        for (int x = 1; x < 16; x++)
            for (int z = 1; z < 17; z++) {
                bool under = line.At(new(x,8,z)) != null;
                DrawSceneBlock(Terrain.MakeBlockValue(BasaltBlock.Index),x,7,z,under ? new Color(135,135,135) : Color.White);
            }
        if (frame >= 144) {
            int view = frame < sequenceFrames ? 0 : frame-sequenceFrames;
            Vector3 aim = view == 2 ? new(8.08f,8.52f,8.48f) : center;
            camera = Matrix.CreateLookAt(viewpoints[view],aim,Vector3.UnitY) *
                Matrix.CreatePerspectiveFieldOfView(MathUtils.DegToRad(80f), (float)w/h, .1f, 2048f);
            env.BillboardDirection = Vector3.Normalize(aim-viewpoints[view]);
            for (int y = 8; y < 17; y++) for (int i = 1; i <= 16; i++) {
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),i,y,2,Color.White);
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),2,y,i,Color.White);
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),i,y,16,Color.White);
            }
        }
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,1),8,8,6,Color.White);
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,0),8,8,11,Color.White);
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,0),6,8,9,Color.White);
        DrawSceneBlock(DevicesBlockManager.GetDeviceValue("CreativeEngineDevice",1),6,8,6,Color.White);
        foreach (Station s in line.Stations) {
            Matrix origin = Matrix.CreateTranslation(new Vector3(s.Position));
            BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Body(s.Kind,s.Face), WorkshopMeshes.Skin, Color.White, 1, ref origin, env);
            var placement = WorkshopMeshes.Basis(s.Face) * Matrix.CreateTranslation(new Vector3(s.Position)+new Vector3(.5f,0,.5f));
            WorkshopRenderer.DrawMoving(batch, s, line, placement, env, poses);
            if (s.Busy) WorkshopRenderer.DrawItem(batch, s, line, env);
        }
        batch.Flush(camera);
        string file = frame < sequenceFrames ? $"frame-{frame:000}" : $"view-{frame-sequenceFrames}";
        RenderTarget2D.Save(target, Path.Combine(output,file+".png"), ImageFileFormat.Png, true);
    }
    Display.RenderTarget = null;
    if (world.Forward == 0 || world.Branch == 0) throw new Exception("Simulation did not feed both lanes");
    for (int i=0;i<1800;i++) line.Advance(WorkshopLine.Step);
    if (world.Forward != 6 || world.Branch != 6 || world.Remaining != 0 || line.Stations.Any(s => s.Busy))
        throw new Exception("Item conservation failed.");
    Console.WriteLine("PASS 288 animation frames + 4 player views; IE2 drive and three chest inventories");
    Console.WriteLine($"PASS 12 ingots -> {world.Forward} steel plates + {world.Branch} copper plates; no lost or extra items");
}

sealed class Demo : ILineWorld {
    readonly SubsystemEnginePower power = new();
    readonly ComponentChest input = new(), straight = new(), side = new();
    public int Forward => straight.GetSlotCount(0);
    public int Branch => side.GetSlotCount(0);
    public int Remaining => input.m_slots.Sum(s => s.Count);
    public Demo(int stock) {
        power.Add(new Point3(6,8,6),new ComponentCreativeEngine());
        straight.m_slots.Add(new());
        side.m_slots.Add(new());
        for (int i=0;i<12;i++) input.m_slots.Add(new() { Value = i%2 == 0 ? CopperIngotBlock.Index : stock, Count = 1 });
    }
    public bool HasMechanicalPower(Point3 p) => power.IsPowered(p,out _);
    public FormingJob? Match(Part kind,int value) => WorkshopWorld.Lookup(kind,value);
    public int TakeOne(Point3 p) => p == new Point3(8,8,6) ? WorkshopWorld.Extract(input) : 0;
    public bool PutOne(Point3 p,int value) {
        if (value != ItemsBlockManager.GetItemID(p.X == 8 ? "SteelPlate" : "CopperPlate"))
            throw new Exception("Unprocessed or misrouted output");
        if (p == new Point3(8,8,11)) return WorkshopWorld.Insert(straight,value);
        return p == new Point3(6,8,9) && WorkshopWorld.Insert(side,value);
    }
    public void Contact(Station bed,bool finished) {}
}
