using System.Text.Json.Nodes;
using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using OpenWorkshop;
using RealmEX.Core;
using RealmEX.Presets.Ponder;
using SCIENEW;

internal static class PonderPreview {
    public static void LoadAssets(string root) {
        string content = Path.Combine(root, "Dependencies/RealmEX/Assets");
        foreach (string path in Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories)) {
            var file = new ContentInfo(Path.GetRelativePath(content, path).Replace('\\', '/'));
            file.SetContentStream(new MemoryStream(File.ReadAllBytes(path)));
            ContentManager.Add(file);
        }
    }

    public static void Run(ModEntity mod, WorkshopBlock block, Dictionary<string, string> languages, string industrial, string output) {
        string Id(int value) => BlocksManager.Blocks[Terrain.ExtractContents(value)].GetCraftingId(value);
        Console.WriteLine("Stock IDs: " + string.Join(", ", new[] { IronOreChunkBlock.Index, ItemsBlockManager.GetItemID("IronOrePowder"),
            ItemsBlockManager.GetItemID("SteelIngot"), ItemsBlockManager.GetItemID("CopperPlate") }.Select(Id)));
        ModsManager.ModList.Add(mod);
        try {
            var errors = new List<string>();
            var registry = RealmPonderContentLoader.Discover(ModsManager.ModList, errors.Add);
            Check(errors.Count == 0, string.Join("\n", errors));
            var entries = registry.Search(tag: "openworkshop:workshop");
            Check(entries.Count == Enum.GetValues<Part>().Length, "Missing or duplicate workshop chapter.");
            foreach (var series in entries.GroupBy(e => e.SeriesId)) {
                var chapters = series.Select(e => e.Tutorial).ToArray();
                foreach (var chapter in chapters)
                    Check(registry.Sequence(chapter.Id).SequenceEqual(chapters), chapter.Id + " jumps outside its series.");
            }
            var displayTerrain=new SubsystemTerrain();
            foreach (string language in new[] { "zh-CN", "en-US" }) {
                LanguageControl.CurrentLanguageName = language;
                LanguageControl.jsonNode = JsonNode.Parse(languages[language]);
                using var local = File.OpenRead(Path.Combine(industrial, "Lang", language + ".json"));
                LanguageControl.loadJson(local);
                mod.GetFile("Assets/Lang/" + language + ".json", stream => LanguageControl.loadJson(stream));
                foreach (var entry in entries) {
                    int value = entry.Subjects.Single();
                    string name = block.GetDisplayName(displayTerrain, value);
                    Check(registry.Search(name, language: language).Contains(entry), entry.Tutorial.Id + " cannot be found by name.");
                    Verify(entry.Tutorial, registry, language, output);
                }
                var index = new RealmPonderIndexDialog(registry, _ => { }, () => { });
                Save(index, 1000, 720, Path.Combine(output, "index-" + language + ".png"));
                index.Close();
                Console.WriteLine($"PASS {language}: {entries.Count} chapters, {entries.Sum(e => e.Tutorial.Keyframes.Count)} steps.");
            }
            foreach (var part in Enum.GetValues<Part>()) {
                foreach (var frame in Mounting.All(part)) {
                    int value = WorkshopBlock.Make(part, frame);
                    var linked = registry.ForSubject(value);
                    Check(linked.Count == 1 && linked[0].Id == "openworkshop:" + part.ToString().ToLowerInvariant(), $"Wrong association for {part} / {frame.Index}.");
                }
            }
            Check(!block.GetType().Assembly.GetReferencedAssemblies().Any(a => a.Name == "RealmEX"), "Unexpected RealmEX runtime dependency.");
            Console.WriteLine("PASS all workshop item orientations, independent replay, sandbox disposal, optional RealmEX.");
        } finally {
            RealmHost.DisposeAll();
            ModsManager.ModList.Remove(mod);
        }
    }

    static void Verify(RealmPonderTutorial tutorial, RealmPonderRegistry registry, string language, string output) {
        var project = GameManager.Project;
        var dialog = new RealmPonderDialog(tutorial, registry);
        string id = tutorial.Id.Split(':')[1];
        try {
            dialog.Update();
            var player = dialog.Player;
            player.IsPaused = true;
            var view = dialog.Children.Find<RealmPonderWidget>("Ponder.Viewport");
            Check(RealmHost.ActiveRealms.Count == 1, id + " did not create a sandbox.");
            int revision = -1;
            int frames = 0;
            var start = player.State.Blocks.ToArray();
            bool found = false;
            var focus = Enum.Parse<Part>(id, true);
            for (int tick = 0; tick <= tutorial.Duration; tick++) {
                player.Seek(tick);
                if (focus==Part.Spanner && player.State.Actors.Values.Any(a=>
                    StructureAssembly.Is(a.ItemValue,Part.Spanner))) found=true;
                if (revision == player.State.GeometryRevision) continue;
                // Paused Update synchronizes the actual terrain presenter, including intermediate poses.
                dialog.Update();
                Check(view.Realm is { IsDisposed: false }, id + " lost its sandbox during replay.");
                revision = player.State.GeometryRevision;
                frames++;
                foreach (var (p, value) in player.State.Blocks) {
                    if (Terrain.ExtractContents(value) != WorkshopBlock.Index) continue;
                    Check(PonderAssembly.IsSnapshot(value), $"{id} has an incomplete model at {p}.");
                    if (WorkshopBlock.Kind(value) == focus) found = true;
                }
            }
            Check(found && player.State.IsFinished, id + " is missing its subject or finish cue.");
            foreach (var (step, i) in tutorial.Keyframes.Select((k, n) => (k, n))) {
                player.SeekKeyframe(i);
                int sample = (focus, i) switch {
                    (Part.Platen, 2) or (Part.Breaker, 2) or (Part.Cable, 3) => 88,
                    (Part.Platen, 3) or (Part.Roller, 3) => 68,
                    (>=Part.Helm, 0) => 94,
                    (Part.Turntable or Part.Hinge, 1 or 2) => 27,
                    _ => 44
                };
                player.Seek(step.Tick + sample);
                view.RefreshPresentation();
                dialog.RefreshPresentation();
                Check(player.State.Overlays.Values.Any(o => o.Kind == RealmPonderOverlayKind.Text &&
                    o.Text.Resolve("zh-CN") != o.Text.Resolve("en-US")), $"{id} step {i} lacks bilingual instructions.");
                if (focus.IsVehicle() && i>0)
                    Check(player.State.Sections.TryGetValue("vehicle",out var moving) && moving.Opacity>.99f &&
                        moving.Offset.Z>1 && (focus!=Part.LiftFan || moving.Offset.Y>0),
                        $"{id} lost its visible travelling section at step {i+1}.");
                VerifyAssembly(focus, i, view.Realm.Project.FindSubsystem<SubsystemTerrain>(true).Terrain);
                if (language == "zh-CN" || i == 1)
                    Save(dialog, 1280, 720, Path.Combine(output, $"{id}-{i + 1}-{language}.png"));
                if (i == 1 && id is "platen" or "stop" or "shaft" or "platform" or "crushhead" or "elevator" or "latch" or "spanner" or "hinge" or "winch" or "rackdrive") {
                    Save(dialog, 390, 844, Path.Combine(output, $"{id}-portrait-{language}.png"));
                    var title = dialog.Children.Find<LabelWidget>("Ponder.Title");
                    var index = dialog.Children.Find<RealmPonderButtonWidget>("Ponder.Index");
                    Check(title.GlobalBounds.Max.X <= index.GlobalBounds.Min.X, id + " overlaps the narrow menu.");
                }
            }
            player.Seek(0);
            view.RefreshPresentation();
            Check(player.State.Blocks.SequenceEqual(start) && GameManager.Project == project, id + " failed to reset in isolation.");
            Console.WriteLine($"{language} {id}: {frames} builds, {tutorial.Duration} ticks, {tutorial.Title.Resolve(language)}");
        } finally {
            dialog.Close();
            Check(RealmHost.ActiveRealms.Count == 0, id + " leaked a realm.");
        }
    }

    // Exercise the actual workshop graph from the cells restored by a chapter jump.
    // These checks catch a rotated shaft, a missing cable arm or two accidentally joined lines.
    static void VerifyAssembly(Part focus, int step, Terrain terrain) {
        WorkshopLine Line(int x, int z) => new PonderAssembly().Connect(terrain, new(x, 1, z));
        Station At(int x, int z) => Line(x,z).At(new(x, 1, z)) ?? throw new Exception($"{focus} missing station at {x},{z}.");
        Station Unit(int height) {
            var p=new Point3(7,height,8);
            return new PonderAssembly().Connect(terrain,p).At(p) ?? throw new Exception("Missing actuator "+focus);
        }
        bool ok = (focus, step) switch {
            (>=Part.Helm, 0) => StructureAssembly.Is(terrain.GetCellValue(8,2,8),Part.Helm) &&
                StructureAssembly.Is(terrain.GetCellValue(8,2,7),Part.Motor) &&
                StructureAssembly.Is(terrain.GetCellValue(9,1,9),focus switch {
                    Part.Propeller or Part.Pontoon => Part.Pontoon, Part.LiftFan => Part.LiftFan, _ => Part.Steering
                }),
            (>=Part.Carrier and <=Part.Tiller, 0) => At(8,9).Kind==Part.Carrier && At(8,10).Kind==Part.Carrier &&
                Terrain.ExtractContents(terrain.GetCellValue(8,2,9))==ChestBlock.Index &&
                StructureAssembly.Is(terrain.GetCellValue(8,2,10),focus.IsMobileTool() ? focus : Part.Mill),
            (>=Part.Carrier and <=Part.Tiller, 1) => Unit(1).Displacement is >0 and <2,
            (>=Part.Carrier and <=Part.Tiller, 2) => At(11,9).Forward==new Point3(10,1,9) &&
                At(11,10).Forward==new Point3(10,1,10) && At(11,9).HasPort(1) &&
                Terrain.ExtractContents(terrain.GetCellValue(12,1,10))==ChestBlock.Index,
            (Part.Hinge, 1) => Unit(3).Displacement is >0 and <1,
            (Part.Turntable, 1) => Unit(1).Displacement is >0 and <1,
            (Part.RackDrive or Part.Rack or Part.Piston, 1) => Unit(1).Displacement is >0 and <3,
            (Part.EndStop, 1) => Unit(1).Displacement is >0 and <3 && At(10,8).Kind==Part.EndStop,
            (Part.Winch or Part.Pulley, 1) => Unit(5).Displacement is >0 and <2 &&
                StructureAssembly.Is(terrain.GetCellValue(8,5,8),Part.Pulley),
            (Part.Ram, 1) or (Part.Platen, 1) or (Part.Breaker, 1) =>
                Line(8,8).ToolAt(new(9,1,8)) is { Kind: Part.Ram },
            (Part.Roller, 3) => Line(9,8).ToolAt(new(9,1,8)) is { Face: 1 },
            (Part.Belt, 1) => At(8,8) is { JoinedRear: true, JoinedFront: true },
            (Part.Belt, 2) => !At(7,8).JoinedFront && !At(9,8).JoinedRear,
            (Part.Rod, 0) => !At(7,8).HasPort(1),
            (Part.Rod, 1) => At(7,8).HasPort(1) && At(8,8).HasPort(1),
            (Part.Shaft, 1) => At(10,8).Gain == .5f,
            (Part.Shaft, 2) => At(10,8).Gain == 2f,
            (Part.Shaft, 3) => At(8,8).HasPort(4) && At(8,8).HasPort(0),
            (Part.Flywheel, 2) => At(7,8).Coupling == Coupling.Neutral && At(10,8).State == Condition.Coasting,
            (Part.Outlet, 1) => At(9,8).State == Condition.NeedEngine,
            (Part.Outlet, 2) => At(9,8).State == Condition.Running,
            (Part.Probe, 1) => At(8,8) is { Feeler: 1, Pull: >= .5f },
            (Part.Stop, 1) => At(10,8).Interlocked && !At(7,8).Interlocked,
            (Part.Stop, 3) => !At(10,8).Interlocked,
            (Part.Cable, 2 or 3) or (Part.Pushrod, 0) => At(10,8).Interlocked && At(10,6).Interlocked,
            (Part.Pushrod, 2) => At(10,8).Interlocked && !At(10,6).Interlocked,
            (Part.Fork, 1) => At(10,8).Coupling == Coupling.Neutral && At(7,8).HasPort(3),
            (Part.Fork, 2) => At(10,8).Coupling == Coupling.Straight,
            (Part.Timer, 1 or 2) => At(7,8).Pulse && At(10,8).Interlocked,
            (Part.Crank, 1) => Line(7,8).ToolAt(new(8,1,8)) is { Kind: Part.Crank },
            (Part.StrokeRod, 0) => Line(7,8).ToolAt(new(9,1,8)) == null,
            (Part.StrokeRod, 1) => Line(7,8).ToolAt(new(9,1,8)) is { Kind: Part.Crank },
            (Part.Fixture or Part.StampHead or Part.CrushHead, 1) =>
                At(9,8).Grip == 1 && At(9,8).Die == (focus == Part.CrushHead ? Part.Breaker : Part.Platen) &&
                Line(7,8).ToolAt(new(9,1,8)) is { Kind: Part.Crank },
            (Part.Elevator, 1) => At(7,8).Lift == 1,
            (Part.Chute, 1) => Terrain.ExtractContents(terrain.GetCellValue(8,2,8)) == WorkshopBlock.Index &&
                WorkshopBlock.Kind(terrain.GetCellValue(8,2,8)) == Part.Chute,
            (Part.Latch, 1) or (Part.Spanner, 0 or 1) => WorkshopBlock.Locked(terrain.GetCellValue(8,2,8)),
            (Part.Spanner, 2) => !WorkshopBlock.Locked(terrain.GetCellValue(8,2,8)),
            (Part.Hoist or Part.Traverse or Part.Platform or Part.Truss, 1) or (Part.Latch, 2) => At(7,8).Displacement is > 0 and < 2,
            _ => true
        };
        Check(ok, $"{focus} step {step + 1} does not operate as demonstrated.");
    }

    static void Save(Widget widget, int width, int height, string path) {
        using var target = new RenderTarget2D(width, height, 1, ColorFormat.Rgba8888, DepthFormat.Depth24Stencil8);
        Display.RenderTarget = target;
        Display.Viewport = new(0, 0, width, height);
        Display.ScissorRectangle = new(0, 0, width, height);
        Display.Clear(new Color(20, 24, 29), 1, 0);
        CanvasWidget canvas = new();
        canvas.Children.Add(widget);
        for (int pass = 0; pass < 3; pass++) Widget.LayoutWidgetsHierarchy(canvas, new(width, height));
        Widget.DrawWidgetsHierarchy(canvas);
        RenderTarget2D.Save(target, path, ImageFileFormat.Png, true);
        Display.RenderTarget = null;
        canvas.Children.Remove(widget);
    }

    static void Check(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
}
