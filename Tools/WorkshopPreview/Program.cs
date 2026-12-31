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
bool linked = args.Length > 3 && args[3] == "shaft";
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
    bool settings = args.Length > 3 && args[3] == "settings";
    bool ponder = args.Length > 3 && args[3] == "ponder";
#if WORKSHOP_PONDER
    if (ponder) PonderPreview.LoadAssets(root);
#else
    if (ponder) throw new InvalidOperationException("Use run.ps1 -Ponder to enable the RealmEX preview.");
#endif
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
    if (ponder || settings) FontManager.Initialize();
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
    foreach (int i in new[] { AirBlock.Index, ShadowBlock.Index, GraniteBlock.Index, DirtBlock.Index, SoilBlock.Index, OakWoodBlock.Index, StoneBrickBlock.Index, BasaltBlock.Index, PlanksBlock.Index, ChestBlock.Index, CopperIngotBlock.Index, IronIngotBlock.Index, IronOreChunkBlock.Index, BasaltSlabBlock.Index })
        BlocksManager.Blocks[i].Initialize();
    if (ponder) {
        // Built-in lessons in the shared RealmEX index also draw host item icons.
        foreach (int i in new[] { AndGateBlock.Index, NotGateBlock.Index, SwitchBlock.Index, WireBlock.Index,
            LedBlock.Index, PumpkinBlock.Index }) BlocksManager.Blocks[i].Initialize();
    }
    Register(new BaseDeviceBlock(), BaseDeviceBlock.Index);
    Register(new BaseDamageableItemBlock(), BaseDamageableItemBlock.Index);
    Register(new BaseNormalBlock(), BaseNormalBlock.Index);
    Register(new BaseItemBlock(), BaseItemBlock.Index);
    WorkshopBlock block = new();
    Register(block, WorkshopBlock.Index);
    Read("OpenWorkshop.csv", stream => BlocksManager.LoadBlocksData(new StreamReader(stream).ReadToEnd()));
    block.Initialize();
    if (block.Behaviors != "WorkshopBlockBehavior" || block.GetCreativeValues().Count() != Enum.GetValues<Part>().Length)
        throw new Exception("Missing block registrations");
    XElement database = new(ContentManager.Get<XElement>("Database"));
    Read("OpenWorkshop.xdb", stream => ModsManager.CombineDataBase(database, stream, "OpenWorkshop"));
    if (ponder) {
        using var template = File.OpenRead(Path.Combine(root, "Dependencies/RealmEX/Assets/RealmEX/PonderSandboxProjectTemplate.xdb"));
        ModsManager.CombineDataBase(database, template, "RealmEX");
    }
    DatabaseManager.LoadDataBaseFromXml(database);
    Console.WriteLine($"PASS packaged model, textures, CSV, database and {Enum.GetValues<Part>().Length} block variants");
    SolarPanelTextureManager.Init(); LEDScreenTextureManager.Init(); WireDrawingManager.Init();
    ItemsBlockManager.Init(); NormalBlockManager.Init(); DevicesBlockManager.Init(); DamageableItemManager.Init();
    typeof(IndustrialModLoader).GetMethod("InitializeBlockTextures", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    if (!ponder && !settings) References();
    FluidsManager.Init();
    XElement xml = null!;
    Read("OpenWorkshop.ier", stream => xml = XElement.Load(stream));
    var reader = new FormattedRecipeReader();
    var recipes = xml.Elements().Select(e => (IECraftingRecipe)reader.Decode(e)!).ToArray();
    var grids = new Dictionary<string,Part>();
    foreach (var recipe in recipes) {
        var part=WorkshopBlock.Kind(recipe.ResultValue);
        foreach (var pattern in recipe.TransformedIngredients) {
            string grid=string.Join('|',pattern);
            if (grids.TryGetValue(grid,out var other) && other!=part)
                throw new Exception($"Shaped recipe conflict: {part} and {other}");
            grids[grid]=part;
        }
    }
    Console.WriteLine($"PASS {grids.Count} distinct workshop crafting layouts including offsets and mirrors.");
    var results=recipes.Select(recipe=>recipe.ResultValue).ToArray();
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
    Console.WriteLine($"PASS {Enum.GetValues<Part>().Length} crafting recipes, SteelIngot -> SteelPlate, iron ore -> 2 IronOrePowder");
#if WORKSHOP_PONDER
    if (ponder) {
        PonderPreview.Run(mod, block, languages, industrial, output);
        return;
    }
#endif
    if (args.Length > 3 && args[3] == "motion") {
        MotionPreview.Run(output,steel,ore);
        return;
    }
    if (settings) {
        SettingsPreview.Run(root, mod, languages, industrial, output, steel);
        return;
    }
    if (args.Length > 3 && args[3] == "transmission") TransmissionPreview.Run(output,steel);
    else if (args.Length > 3 && args[3] == "factory") FactoryPreview.Run(output,steel,args.Contains("stills"));
    else if (args.Length > 3 && args[3] == "control") FactoryPreview.InterlockDemo(output,steel,args.Contains("stills"));
    else Render(block, steel);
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
    Console.WriteLine($"PASS rendered 8 Survivalcraft, 12 IE2 and {Enum.GetValues<Part>().Length} workshop references");
}

// Inspect the packaged vertices after the same pose and UV operations used by the game.
// Each of the three joins must pair both edges of the top web and of the return web.
void VerifyWeb(WorkshopLine line) {
    Dictionary<(int Z, int X, int Y), (float U, float V)> edges = [];
    List<Pose> poses = [];
    int pairs = 0, bends = 0, pulleys = 0;
    foreach (Station belt in line.Stations.Where(s => s.Kind == Part.Belt)) {
        Motion.PoseParts(belt,line,poses);
        foreach (Pose pose in poses) {
            if (pose.Name == "GreenNose") bends++;
            if (pose.Name == "Tensioner") pulleys++;
            if (pose.Name != "GreenReach") continue;
            var mesh = WorkshopMeshes.Lit(pose.Name,pose.Matrix,pose.SurfacePhase);
            for (int i = 0; i < 4; i++) {
                var v = mesh.Vertices.Array[i];
                Vector3 p = Vector3.Transform(v.Position,pose.Matrix);
                if (Math.Abs(Math.Abs(p.Z)-.5f) > .0001f) continue;
                var key = (belt.Position.Z + (p.Z > 0 ? 1 : 0), (int)MathF.Round(p.X*10000), (int)MathF.Round(p.Y*10000));
                float u = v.TextureCoordinates.X * WorkshopMeshes.Skin.Width;
                float vCoord = v.TextureCoordinates.Y * WorkshopMeshes.Skin.Height;
                if (edges.Remove(key,out var other)) {
                    float delta = Math.Abs(other.U-u);
                    if (Math.Min(delta, Math.Abs(delta-128)) > .03f || Math.Abs(other.V-vCoord) > .03f)
                        throw new Exception($"Web coordinates disagree at {key}: {delta} texels");
                    pairs++;
                } else edges[key] = (u,vCoord);
            }
        }
    }
    if (pairs != 12 || edges.Count != 0 || bends != 2 || pulleys != 2)
        throw new Exception($"Open conveyor seam: {pairs} pairs, {edges.Count} unpaired corners, {bends} bends and {pulleys} pulleys");
}

void VerifyMounts(WorkshopBlock block,BlockGeometryGenerator generator) {
    int tested = 0;
    foreach (int value in block.GetCreativeValues()) {
        Part kind = WorkshopBlock.Kind(value);
        foreach (var frame in Mounting.All(kind)) {
            int oriented = WorkshopBlock.Make(kind,frame);
            if (WorkshopBlock.Kind(oriented) != kind || WorkshopBlock.Frame(oriented) != frame)
                throw new Exception("Lost block orientation");
            using var geometry = new TerrainGeometry(WorkshopMeshes.Skin);
            block.GenerateTerrainVertices(generator,geometry,oriented,8,8,8);
            if (geometry.Subsets.Sum(s => s.Vertices.Count) < 100) throw new Exception("Empty terrain body");
            if (kind.HasBase()) {
                var normal = new Vector3(Layout.Steps[frame.Up]);
                var mesh = WorkshopMeshes.Body(kind,frame);
                float closest = 1;
                for (int n=0;n<mesh.Vertices.Count;n++) {
                    var p = mesh.Vertices.Array[n].Position;
                    float height = Vector3.Dot(p-new Vector3(.5f),normal)+.5f;
                    closest = Math.Min(closest,height);
                    if (height < -.0001f || height > 1.0001f)
                        throw new Exception($"{kind} crosses its supporting surface");
                }
                var boxes = block.GetCustomInteractionBoxes(null!,oriented);
                var corner = normal.X+normal.Y+normal.Z > 0 ? boxes[0].Min : boxes[0].Max;
                float foot = Vector3.Dot(corner-new Vector3(.5f),normal)+.5f;
                if (Math.Abs(closest)>.0001f || Math.Abs(foot)>.0001f)
                    throw new Exception($"Floating foot or selection box on {kind} mounting {frame.Index}");
            }
            tested++;
        }
    }
    Console.WriteLine($"PASS terrain meshing at all {tested} orientations");
}

void Render(WorkshopBlock block, int stock) {
    var world = new Demo(stock, linked);
    var line = new WorkshopLine(world);
    void Add(Part kind, int x, int z, int face = 0) => line.Add(new Station(new Point3(8+x, 8, 8+z), kind, face));
    if (linked) {
        Add(Part.Drive, -4, 0, 2);
        Add(Part.Shaft, -3, 0, 1);
        Add(Part.Shaft, -2, 0, 1);
        line.SetCoupling(line.At(new(5,8,8))!, Coupling.Reduce);
    }
    else {
        Add(Part.Drive, -2, -1, 1);
        Add(Part.Shaft, -2, 0);
        line.SetCoupling(line.At(new(6,8,8))!, Coupling.Distributor);
    }
    Add(Part.Ram, -1, 0, 1);
    Add(Part.Platen, 0, 0);
    Add(Part.Feeder, 0, -1);
    Add(Part.Junction, 0, 1);
    line.At(new(8,8,9))!.Mirrored = true;
    line.At(new(8,8,9))!.Sample = ItemsBlockManager.GetItemID("CopperPlate");
    Add(Part.Roller, -1, 1, 3);
    Add(Part.Belt, 0, 2);
    if (linked) for (int i = 3; i <= 5; i++) Add(Part.Belt, 0, i);
    using var terrain = new Terrain();
    terrain.AllocateChunk(0, 0).State = TerrainChunkState.Valid;
    var subsystem = new SubsystemTerrain { Terrain = terrain };
    var generator = new BlockGeometryGenerator(terrain, subsystem, null, null, null, null);
    for (int x = 2; x < 14; x++)
        for (int y = 5; y < 13; y++)
            for (int z = 2; z < 14; z++)
                terrain.SetCellValueFast(x, y, z, Terrain.MakeBlockValue(0, 15, 0));
    foreach (var s in line.Stations)
        terrain.SetCellValueFast(s.Position.X,8,s.Position.Z,Terrain.ReplaceLight(WorkshopBlock.Make(s.Kind,s.Frame),15));
    VerifyMounts(block,generator);
    const int w = 960, h = 640;
    using var target = new RenderTarget2D(w, h, 1, ColorFormat.Rgba8888, DepthFormat.Depth24Stencil8);
    Display.RenderTarget = target;
    Display.Viewport = new(0,0,w,h);
    Display.ScissorRectangle = new(0,0,w,h);
    var batch = new PrimitivesRenderer3D();
    var env = new DrawBlockEnvironmentData { Light = 15, Humidity = 8, Temperature = 12 };
    Vector3 center = new(7.6f,8.44f,9f), eye = new(8,6.5f,2.7f);
    if (linked) { center = new(7.35f, 8.35f, 10.28f); eye = new(-7.4f, 8.5f, 4.2f); }
    float width = linked ? 10.65f : 7.58f;
    Matrix camera = Matrix.CreateLookAt(center + eye, center, Vector3.UnitY) * Matrix.CreateOrthographic(width, width*h/w, -20, 20);
    env.BillboardDirection = -Vector3.Normalize(eye);
    var poses = new List<Pose>();
    for (int t = 0; t < 150; t++) line.Advance(WorkshopLine.Step);
    Vector3[] viewpoints = [new(9.8f, 8 + 1.77f*.875f, 10.42f), new(11.4f, 8 + 1.77f*.875f, 12.26f),
        new(9.16f, 8 + 1.77f*.875f, 9.26f), new(11.18f,8+1.77f*.875f,9f)];
    if (linked) {
        viewpoints = [new(6.53f, 9.64f, 12.72f), new(6.05f, 9.72f, 6.93f),
            new(6.35f, 9.65f, 12.72f),new(10.8f,10.18f,10.16f)];
        // Start filming as soon as the press delivers the first steel plate to the long web.
        int ticks = 0;
        while (!line.At(new(8,8,10))!.Busy && ticks++ < 1800) line.Advance(WorkshopLine.Step);
        if (ticks >= 1800) throw new Exception("No plate entered the linked belt");
        Console.WriteLine($"PASS first plate on the belt after {150+ticks} simulation steps");
    }
    const int sequenceFrames = 288;
    for (int frame = 0; frame < sequenceFrames+viewpoints.Length; frame++) {
        if (linked && frame == 37) line.ToggleClutch(line.At(new(6,8,8))!);
        if (linked && frame == 81) {
            if (line.At(new(8,8,11))!.Speed != 0 || line.At(new(5,8,8))!.Speed == 0)
                throw new Exception("Clutch did not isolate the belt");
            Console.WriteLine("PASS stopped downstream while input remained driven");
            line.ToggleClutch(line.At(new(6,8,8))!);
        }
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
        if (linked && frame is 0 or 51 or 99 or 183 or 287) VerifyWeb(line);
        if (frame == 99 && linked) {
            camera = Matrix.CreateLookAt(center + eye, center, Vector3.UnitY) *
                Matrix.CreateOrthographic(width, width*h/w, -20, 20);
            env.BillboardDirection = -Vector3.Normalize(eye);
        }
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
        if (frame >= 144 || linked && frame >= 25 && frame < 99) {
            int view = frame < sequenceFrames ? 0 : frame-sequenceFrames;
            Vector3 aim = view == 2 ? new(8.08f,8.52f,8.48f) : center;
            if (linked) {
                if (frame < 99) view = 1;
                else if (frame < 212) view = 2;
                else if (frame < sequenceFrames) view = 0;
                aim = view switch {
                    1 => new(6.19f,8.45f,8.52f), 2 => new(8.48f,8.38f,11.58f),
                    _ => new(8.28f,8.38f,10.15f)
                };
            }
            camera = Matrix.CreateLookAt(viewpoints[view],aim,Vector3.UnitY) *
                Matrix.CreatePerspectiveFieldOfView(MathUtils.DegToRad(80f), (float)w/h, .1f, 2048f);
            env.BillboardDirection = Vector3.Normalize(aim-viewpoints[view]);
            for (int y = 8; y < 17; y++) for (int i = 1; i <= 16; i++) {
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),i,y,2,Color.White);
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),2,y,i,Color.White);
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),15,y,i,Color.White);
                DrawSceneBlock(Terrain.MakeBlockValue(StoneBrickBlock.Index),i,y,16,Color.White);
            }
        }
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,1),8,8,6,Color.White);
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,0),8,8,linked ? 14 : 11,Color.White);
        DrawSceneBlock(Terrain.MakeBlockValue(ChestBlock.Index,0,0),6,8,9,Color.White);
        DrawSceneBlock(DevicesBlockManager.GetDeviceValue("CreativeEngineDevice",1),linked ? 3 : 6,8,linked ? 8 : 6,Color.White);
        foreach (Station s in line.Stations) {
            Matrix origin = Matrix.CreateTranslation(new Vector3(s.Position));
            BlocksManager.DrawMeshBlock(batch, WorkshopMeshes.Body(s.Kind,s.Frame), WorkshopMeshes.Skin, Color.White, 1, ref origin, env);
            var placement = s.Frame.Basis * Matrix.CreateTranslation(new Vector3(s.Position)+new Vector3(.5f,0,.5f));
            WorkshopRenderer.DrawMoving(batch, s, line, placement, env, poses);
            if (s.Busy) WorkshopRenderer.DrawItem(batch, s, line, env);
        }
        batch.Flush(camera);
        string file = frame < sequenceFrames ? $"frame-{frame:000}" : $"view-{frame-sequenceFrames}";
        RenderTarget2D.Save(target, Path.Combine(output,file+".png"), ImageFileFormat.Png, true);
    }
    Display.RenderTarget = null;
    if (linked) Console.WriteLine("PASS four joined belt cells, two pulleys, 12 matched position/UV pairs at five instants");
    Console.WriteLine($"Preview collection: {world.Forward} steel, {world.Branch} copper");
    if (world.Forward == 0 || world.Branch == 0) throw new Exception("Simulation did not feed both lanes");
    for (int i=0;i<3600;i++) line.Advance(WorkshopLine.Step);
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
    readonly Point3 m_end;
    public Demo(int stock, bool linked) {
        Ports = new EnginePorts(power);
        m_end = new Point3(8,8,linked ? 14 : 11);
        power.Add(linked ? new Point3(3,8,8) : new Point3(6,8,6),new ComponentCreativeEngine());
        straight.m_slots.Add(new());
        side.m_slots.Add(new());
        for (int i = 0; i < 12; i++) {
            // Paired steel blanks keep both the disconnect and the subsequent long run visible.
            bool copper = linked ? i % 4 is 0 or 3 : i % 2 == 0;
            input.m_slots.Add(new() { Value = copper ? CopperIngotBlock.Index : stock, Count = 1 });
        }
    }
    public bool HasMechanicalPower(Point3 p, int port) => Ports.Input(p,port);
    public void SetOutlet(Station s, bool connected) => Ports.SetOutlet(s,connected);
    public EnginePorts Ports { get; }
    public FormingJob? Match(Part kind,int value) => WorkshopWorld.Lookup(kind,value);
    public int TakeOne(Point3 p) => p == new Point3(8,8,6) ? WorkshopWorld.Extract(input) : 0;
    public bool PutOne(Point3 p,int value) {
        if (value != ItemsBlockManager.GetItemID(p.X == 8 ? "SteelPlate" : "CopperPlate"))
            throw new Exception("Unprocessed or misrouted output");
        if (p == m_end) return WorkshopWorld.Insert(straight,value);
        return p == new Point3(6,8,9) && WorkshopWorld.Insert(side,value);
    }
    public void Contact(Station bed,bool finished) {}
}
