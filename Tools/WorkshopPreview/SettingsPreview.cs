using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using GameEntitySystem;
using System.Runtime.CompilerServices;
using OpenWorkshop;
using SCIENEW;
using System.Text.Json.Nodes;

internal static class SettingsPreview {
    // Use the host's input, layout, fonts, block icons and dialog lifecycle in an isolated viewport.
    public static void Run(string root, ModEntity mod, Dictionary<string,string> languages, string industrial, string output, int steel) {
        var previous = ScreensManager.RootWidget;
        using var backdrop = Texture2D.Load(Path.Combine(root, "Addons/OpenWorkshop/Art/Factory.png"));
        int layouts = 0, legends = 0, drags = 0;
        HashSet<string> overflow = [];
        try {
            var click = ContentManager.Get<Engine.Audio.SoundBuffer>(SubsystemWorkshopBlockBehavior.InteractionSound);
            Check(click.SamplesCount > 0, "Workshop interaction sound is empty.");
            _ = ContentManager.Get<Engine.Audio.SoundBuffer>("Audio/UI/ItemMoved");
            Console.WriteLine("PASS workshop interaction and ItemMoved sound buffers.");
            int driver = ItemsBlockManager.GetItemID("Screwdriver");
            int reverse = ItemsBlockManager.GetItemID("Screwdriver_Reverse");
            Check(WorkshopControls.IsScrewdriver(driver) && WorkshopControls.IsScrewdriver(reverse), "Missing industrial tools.");
            var creative = new ComponentCreativeInventory { m_slots = [steel, driver], m_visibleSlotsCount = 1 };
            var bench = new Station(default, Part.Roller, 0);
            var sampleLine = new WorkshopLine(new PonderAssembly());
            sampleLine.Add(bench);
            var test = new WorkshopControls(sampleLine, bench, creative, _ => { });
            Check(test.Tool == 0 && test.Apply(Operation.Load, steel) == ActionResult.Done &&
                creative.GetSlotValue(0) == steel && bench.Value == steel, "Creative catalog leaked into hotbar or lost stack.");
            Check(test.Intent(4) == Interaction.Panel, "An occupied deck cannot accept a second item.");
            bench.Clear();
            Check(test.Intent(4) == Interaction.Feed && test.Intent(1) == Interaction.Panel, "Hand-fed stock route.");
            foreach (int value in new[] { driver, reverse, WorkshopBlock.Make(Part.Belt) }) {
                creative.m_slots[0] = value;
                Check(test.Intent(4) == Interaction.PassThrough, "A tool or a workshop part was intercepted.");
            }
            creative.m_slots[0] = GraniteBlock.Index;
            Check(test.Intent(4) == Interaction.Feed && test.Intent(1) == Interaction.PassThrough, "Top feed vs side placement.");
            Check(test.Apply(Operation.Load, GraniteBlock.Index) == ActionResult.Done, "Block as stock.");
            creative.m_slots[0] = 0;
            Check(test.Intent(4) == Interaction.Collect && test.Intent(0) == Interaction.Panel, "Empty hand routing.");
            var junction = new Station(Point3.UnitZ, Part.Junction, 0);
            sampleLine.Add(junction);
            var sample = new WorkshopControls(sampleLine, junction, creative, _ => { });
            creative.m_slots[0] = GraniteBlock.Index;
            Check(sample.Intent(4) == Interaction.Sample && sample.SetSample(sample.Held) == ActionResult.Done &&
                junction.Sample == GraniteBlock.Index && !junction.Busy && sample.Held == GraniteBlock.Index, "Sample shortcut.");
            Console.WriteLine("PASS top feed, quick pickup, block filter, side placement, screwdrivers and creative hotbar routing.");
            var panels=Enum.GetValues<Part>().Where(k=>k.HasPanel()).ToArray();
            foreach (string language in new[] { "zh-CN", "en-US" }) {
                LanguageControl.CurrentLanguageName = language;
                LanguageControl.jsonNode = JsonNode.Parse(languages[language]);
                using var local = File.OpenRead(Path.Combine(industrial, "Lang", language + ".json"));
                LanguageControl.loadJson(local);
                mod.GetFile("Assets/Lang/" + language + ".json", stream => LanguageControl.loadJson(stream));
                foreach (Part kind in panels) {
                    CanvasWidget canvas = new() { IsHitTestVisible = false };
                    ScreensManager.RootWidget = canvas;
                    RectangleWidget photo = new() { FillColor = Color.White, OutlineColor = Color.Transparent, IsHitTestVisible = false };
                    canvas.Children.Add(photo);
                    CanvasWidget owner = new() { Size = new(float.PositiveInfinity), IsHitTestVisible = false, WidgetsHierarchyInput = new(WidgetInputDevice.None) };
                    canvas.Children.Add(owner);
                    ComponentInventory inventory = new() { m_slots = [new() { Value = steel, Count = 2 }, new() { Value = driver, Count = 1 }] };
                    var game = (GameWidget)RuntimeHelpers.GetUninitializedObject(typeof(GameWidget));
                    var data = (PlayerData)RuntimeHelpers.GetUninitializedObject(typeof(PlayerData));
                    game.GuiWidget = owner;
                    game.PlayerData = data;
                    game.m_widgetsHierarchyInput = owner.Input;
                    game.m_activeCamera = new LoadingCamera(game);
                    data.m_gameWidget = game;
                    var input = new ComponentInput();
                    var player = new ComponentPlayer { PlayerData = data, ComponentInput = input };
                    data.ComponentPlayer = player;
                    var modal = new CanvasWidget {
                        Name = "ModalPanelContainer", IsHitTestVisible = false,
                        HorizontalAlignment = WidgetAlignment.Center, VerticalAlignment = WidgetAlignment.Center
                    };
                    owner.Children.Add(modal);
                    var gui = new ComponentGui {
                        m_componentPlayer = player, m_modalPanelContainerWidget = modal,
                        ShortInventoryWidget = new ShortInventoryWidget()
                    };
                    player.ComponentGui = gui;
                    // Supply only the unrelated HUD controls read by the real HandleInput dispatch.
                    foreach (var field in typeof(ComponentGui).GetFields())
                        if (!field.IsStatic && field.FieldType == typeof(ButtonWidget))
                            field.SetValue(gui, new BitmapButtonWidget { IsVisible = false });
                    var project = new Project();
                    project.m_subsystems.Add(new SubsystemBlockBehaviors {
                        m_blockBehaviorsByContents = Enumerable.Repeat(Array.Empty<SubsystemBlockBehavior>(), BlocksManager.Blocks.Length).ToArray()
                    });
                    project.m_subsystems.Add(new SubsystemTerrain {
                        SubsystemAnimatedTextures = new SubsystemAnimatedTextures {
                            m_subsystemBlocksTexture = new SubsystemBlocksTexture { BlocksTexture = BlocksTexturesManager.DefaultBlocksTexture }
                        }
                    });
                    var entity = new Entity { m_project = project, m_components = [inventory,player,input] };
                    inventory.m_entity = player.m_entity = input.m_entity = entity;
                    for (int i = inventory.SlotsCount; i < 26; i++) inventory.m_slots.Add(new());
                    void Stock(int index, int value, int count) => inventory.m_slots[index] = new() { Value = value, Count = count };
                    Stock(2, GraniteBlock.Index, 16);
                    Stock(3, ItemsBlockManager.GetItemID("CopperPlate"), 7);
                    Stock(4, WorkshopBlock.Make(Part.Belt), 5);
                    Stock(5, WorkshopBlock.Make(Part.Rod), 8);
                    Stock(6, WorkshopBlock.Make(Part.Drive), 1);
                    Stock(7, CopperIngotBlock.Index, 4);
                    Stock(10, GraniteBlock.Index, 16);
                    Stock(11, ItemsBlockManager.GetItemID("CopperPlate"), 7);
                    Stock(23, IronIngotBlock.Index, 5);
                    Stock(25, PlanksBlock.Index, 12);
                    Stock(12, ChestBlock.Index, 3);
                    Stock(13, WorkshopBlock.Make(Part.Junction), 1);
                    Stock(14, WorkshopBlock.Make(Part.Probe), 1);
                    Stock(15, ItemsBlockManager.GetItemID("SteelPlate"), 2);
                    Stock(19, WorkshopBlock.Make(Part.Roller), 3);
                    Stock(20, WorkshopBlock.Make(Part.Breaker), 1);
                    Stock(22, WorkshopBlock.Make(Part.Platen), 2);
                    var quickbar = gui.ShortInventoryWidget;
                    quickbar.AssignComponents(inventory);
                    quickbar.HorizontalAlignment = WidgetAlignment.Center;
                    quickbar.VerticalAlignment = WidgetAlignment.Far;
                    var hudDrag = new DragHostWidget();
                    owner.Children.Add(quickbar);
                    owner.Children.Add(hudDrag);
                    var line = new WorkshopLine(new PonderAssembly());
                    var station = new Station(default, kind, 0);
                    line.Add(station);
                    line.Advance(WorkshopLine.Step);
                    int block = WorkshopBlock.Make(kind);
                    var rotator = BlockInterfaceResolver.ResolveFromValue<IRotatableDevice>(block);
                    Check(rotator is WorkshopBlock, "Screwdriver cannot resolve " + kind);
                    var controls = new WorkshopControls(line, station, inventory, reverseTurn => {
                        block = rotator!.GetNextDirection(block, reverseTurn);
                        var frame = WorkshopBlock.Frame(block);
                        line.Rotate(station, frame.Front, frame.Up);
                    });
                    WorkshopPanelWidget dialog = new(controls, gui);
                    foreach (var slot in dialog.AllChildren.OfType<InventorySlotWidget>()) slot.m_gameWidget = game;
                    gui.ModalPanelWidget = dialog;
                    gui.EndModalPanelAnimation();
                    dialog.Update();
                    Check(dialog.ParentWidget == modal && gui.IsInventoryVisible() && !DialogsManager.HasDialogs(owner),
                        "Panel must belong to the inventory layer of the current player.");
                    Check(!station.Busy && station.Winding == 0 && !station.Mirrored && !station.Reversed &&
                        station.Ratio == Ratio.Direct && inventory.GetSlotCount(0) == 2, "Opening settings changed a machine.");
                    Layout(390, 844);
                    switch (kind) {
                        case Part.Drive:
                            Click("Low"); Click("Wind"); Click("Wind");
                            Check(station.Winding == 12 && station.Ratio == Ratio.Low, "Hand drive controls failed.");
                            line.Advance(.2f);
                            break;
                        case Part.Shaft:
                            Click("Disengage"); Click("Reduce");
                            Check(station.ManualCoupling == Coupling.Neutral && station.ResumeCoupling == Coupling.Reduce,
                                "Gear preset silently reconnected the shaft.");
                            Click("Engage");
                            Check(station.ManualCoupling == Coupling.Reduce, "Clutch did not restore the selected gear.");
                            var motor = new Station(-Point3.UnitZ, Part.Drive, 0);
                            motor.Wind();
                            line.Add(motor);
                            for (int i = 0; i < 6; i++) line.Advance(.25f);
                            Check(station.Speed > 0 && station.OutputSpeed == station.Speed / 2,
                                "Reduction preview must be powered through the rear port.");
                            break;
                        case Part.Probe:
                            Click("Jam"); Check(station.Reversed, "Probe mode"); break;
                        case Part.Stop or Part.Fork:
                            Click("Slack"); Check(station.Reversed, "Actuator mode"); break;
                        case Part.Junction:
                            Click("SetFilter"); Click("Flip");
                            Check(station.Sample == steel && station.Mirrored && inventory.GetSlotCount(0) == 2, "Filter consumed stock or did not flip.");
                            break;
                        case Part.Platen:
                            Click("Load"); Check(station.Value == steel && inventory.GetSlotCount(0) == 1, "Load did not consume exactly one.");
                            break;
                    }
                    if (kind == Part.Junction) {
                        var drive = new Station(-Point3.UnitZ, Part.Drive, 0);
                        line.Add(drive);
                        drive.Wind();
                        for (int tick = 0; tick < 6; tick++) line.Advance(.25f);
                        Check(station.Speed > 0 && !station.Busy, "Diverter should spin without consuming its sample.");
                        Layout(844, 390);
                        Draw(canvas, 844, 390, Path.Combine(output, $"Junction-run-844-{language}.png"));
                    }
                    foreach (var (width,height) in new[] { (320,568), (390,844), (568,320), (1280,720) }) {
                        Layout(width, height);
                        Draw(canvas, width, height, Path.Combine(output, $"{kind}-{width}-{language}.png"));
                    }
                    // Exercise short and wide layout boundaries and the other state of dynamic actions.
                    foreach (var (width,height) in new[] { (496,280), (520,700), (604,800), (852,393), (640,360) })
                        Layout(width,height);
                    if (kind == Part.Shaft) {
                        Click("Disengage");
                        station.Speed = 6;
                        station.FreeSpeed = 5.75f;
                        Layout(320,568);
                        Layout(496,280);
                        Layout(568,320);
                        Layout(628,345);
                        Click("Engage");
                        station.State = Condition.GearConflict;
                        station.Speed = 0;
                        Layout(568,320);
                        Layout(320,568);
                        station.State = Condition.Stalled;
                        Layout(568,320);
                        station.State = Condition.Idle;
                        Click("Distributor");
                        Layout(320,568);
                    }
                    if (kind == Part.Drive) {
                        Layout(390,844);
                        var stop = Find("Cut");
                        var position = Center(stop);
                        Click("Cut", Center(((ContainerWidget)stop.ParentWidget).Children.Find<RectangleWidget>("Sign")));
                        Check(station.Disengaged, "Pressing the stop sign failed.");
                        Layout(390,844);
                        var start = Find("Connect");
                        Check(Center(start) == position, "Start moved after stopping.");
                        Draw(canvas,390,844,Path.Combine(output, $"Drive-open-390-{language}.png"));
                        Layout(320,568); Layout(568,320); Layout(390,844);
                        Click("Connect", Center(start.ParentWidget.Children.Find<LabelWidget>("Caption")));
                        Check(!station.Disengaged, "Pressing the start legend failed.");
                        Click("High"); Click("Wind");
                        Layout(320,568);
                    }
                    if (kind.IsTable()) {
                        Layout(1280,720);
                        if (kind.IsDie()) {
                            if (!station.Busy) station.TryLoad(GraniteBlock.Index, 0, true);
                            station.Hits = 1;
                            Layout(568, 320);
                            var steps = dialog.Children.Find<ValueBarWidget>("Steps");
                            Check(steps.BarsCount == (kind == Part.Platen ? 2 : 3) &&
                                Math.Abs(steps.Value * steps.BarsCount - 1) < .01f, "Wrong stroke indicator.");
                            Draw(canvas, 568, 320, Path.Combine(output, $"{kind}-strike-568-{language}.png"));
                        } else if (kind != Part.Junction) {
                            station.TryLoad(steel, 0);
                            station.Travel = -.4f;
                            Layout(568, 320);
                            var cursor = dialog.Children.Find<RectangleWidget>("Position");
                            float before = Center(cursor).X;
                            station.Travel = station.Handoff * .7f;
                            Layout(568, 320);
                            Check(cursor.IsVisibleGlobal && Center(cursor).X > before, "Conveyor marker did not follow stock.");
                            Draw(canvas, 568, 320, Path.Combine(output, $"{kind}-carry-568-{language}.png"));
                            station.Clear();
                        }
                        if (kind == Part.Breaker) station.Clear();
                        if (station.Busy) Click("Take");
                        if (kind == Part.Junction) Click("ClearFilter");
                        ExerciseDrag();
                        var load = Find("Load");
                        owner.Input.Press = owner.Input.Tap = Center(load);
                        Tick();
                        Check(station.TryLoad(steel, 0), "Failed to insert moving piece.");
                        dialog.Update();
                        owner.Input.Clear();
                        owner.Input.Click = new Segment2(Center(load), Center(load));
                        Tick();
                        owner.Input.Clear();
                        Check(station.Busy && inventory.GetSlotCount(0) == 2, "Release accidentally took incoming stock.");
                        Layout(320,568);
                        station.Clear();
                        inventory.m_slots[0].Count = 0;
                        dialog.Update();
                        Layout(320,568);
                        Layout(496,280);
                        Layout(568,320);
                        if (kind == Part.Junction) { Click("SetFilter"); Layout(320,568); }
                    }
                    if (kind != Part.Cable) {
                        int before = block;
                        Click("Turn");
                        Check(before != block, "Tool did not turn " + kind);
                        inventory.m_slots[1].Value = reverse;
                        Layout(320,568);
                        Click("Turn");
                        Check(before == block, "Reverse tool failed on " + kind);
                        inventory.m_slots[1].Count = 0;
                        dialog.Update();
                        if (kind == Part.Drive) {
                            Layout(390,844);
                            Draw(canvas,390,844,Path.Combine(output, $"NoTool-390-{language}.png"));
                        }
                        Click("Turn");
                        Check(before == block, "Free turn without tool.");
                        Layout(320,568);
                        Layout(568,320);
                    }
                    if (kind == Part.Drive) Click("Close");
                    else if (kind == Part.Shaft) {
                        owner.Input.Click = new Segment2(new(10,10),new(10,10));
                        dialog.Update();
                    } else if (kind == Part.Belt) {
                        owner.Input.Back = true;
                        gui.HandleInput();
                    } else if (kind == Part.Ram) {
                        line.Remove(station.Position);
                        dialog.Update();
                    } else {
                        input.m_playerInput.ToggleInventory = true;
                        gui.HandleInput();
                        input.m_playerInput.ToggleInventory = false;
                    }
                    if (gui.m_modalPanelAnimationData != null) gui.EndModalPanelAnimation();
                    Check(gui.ModalPanelWidget == null && dialog.ParentWidget == null, "Did not close " + kind);
                    ClickableWidget Find(string name) => dialog.Children.Find<ClickableWidget>("Workshop." + name);
                    void Tick() {
                        bool mouse = false;
                        Widget.UpdateWidgetsHierarchy(hudDrag, ref mouse);
                        if (quickbar.IsVisible) Widget.UpdateWidgetsHierarchy(quickbar, ref mouse);
                        Widget.UpdateWidgetsHierarchy(dialog, ref mouse);
                    }
                    void Click(string name, Vector2? at = null) {
                        var hit = Find(name);
                        var point = at ?? Center(hit);
                        Check(hit.IsEnabled && dialog.HitTestGlobal(point) == hit, "Unreachable " + name + " on " + kind);
                        owner.Input.Tap = owner.Input.Press = point;
                        Tick();
                        owner.Input.Clear();
                        owner.Input.Click = new Segment2(point, point);
                        Tick();
                        owner.Input.Clear();
                        Tick();
                    }
                    void ExerciseDrag() {
                        var bag = dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.10");
                        var target = dialog.Children.Find<InventorySlotWidget>("Workshop.Workpiece");
                        var dest = dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.18");
                        var host = target.DragHostWidget;
                        void Drag(Widget from, Widget to, Action? change = null, DragMode mode = DragMode.AllItems) {
                            var active = ((InventorySlotWidget)from).DragHostWidget;
                            owner.Input.Press = owner.Input.Tap = Center(from);
                            Tick();
                            owner.Input.Tap = null;
                            owner.Input.DragMode = mode;
                            owner.Input.Drag = Center(from);
                            Tick();
                            Check(active.IsDragInProgress, $"Did not start {from.Name} to {to.Name}");
                            owner.Input.Drag = owner.Input.Press = Center(to);
                            Tick();
                            change?.Invoke();
                            owner.Input.Clear();
                            Tick();
                            Check(!active.IsDragInProgress, "Did not complete drag.");
                            drags++;
                        }
                        Layout(320, 480);
                        Layout(480, 270);
                        Layout(1280, 720);
                        var quick = quickbar.AllChildren.OfType<InventorySlotWidget>().First(w => w.m_slotIndex == 0);
                        Check(quick.HitTestGlobal(Center(Find("Close")), w => w is IDragTargetWidget) == dialog,
                            "Empty panel must intercept quickbar drops before the world.");
                        Drag(quick, Find("Close"));
                        Check(inventory.GetSlotCount(0) == 2 && !station.Busy, "Quickbar leaked into the world.");
                        Drag(quick, target);
                        Check(station.Value == steel && inventory.GetSlotCount(0) == 1, "Quickbar cannot reach workpiece.");
                        Drag(target, quick);
                        Check(!station.Busy && inventory.GetSlotCount(0) == 2, "Workpiece cannot reach native quickbar.");
                        Drag(bag, Find("Close"));
                        Check(inventory.GetSlotCount(10) == 16 && !station.Busy, "Release outside the grid moved stock.");
                        if (kind == Part.Junction) {
                            var filter = dialog.Children.Find<WorkshopSample>("Workshop.Sample");
                            Drag(bag, filter);
                            Check(station.Sample == GraniteBlock.Index && inventory.GetSlotCount(10) == 16 && !station.Busy,
                                "Sample must not remove stock.");
                            Click("ClearFilter");
                        }
                        Drag(bag, target);
                        Check(station.Value == GraniteBlock.Index && station.Count == 1 && inventory.GetSlotCount(10) == 15,
                            "A full-stack drag must insert a single item.");
                        Drag(bag, target);
                        Check(station.Count == 1 && inventory.GetSlotCount(10) == 15, "An occupied deck took more stock.");
                        if (kind == Part.Junction) {
                            var filter = dialog.Children.Find<WorkshopSample>("Workshop.Sample");
                            Layout(844, 390);
                            // Flush the native slot's previous one-frame hover ring before the next drag.
                            Draw(canvas, 844, 390);
                            Drag(dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.11"), filter, () => {
                                Check(filter.Previewing && station.Sample == 0, "Hovering should only preview the sample.");
                                Widget.LayoutWidgetsHierarchy(canvas, new(844, 390));
                                var caption = ((ContainerWidget)host.m_dragWidget).Children.Find<LabelWidget>("InventoryDragWidget.Name");
                                Check(caption.GlobalBounds.Min.X >= 0 && caption.GlobalBounds.Max.X <= 844 &&
                                    caption.GlobalBounds.Min.Y >= 0 && caption.GlobalBounds.Max.Y <= 390 && caption.Text.Contains("×7"),
                                    "Drag caption or stack count off screen.");
                                Draw(canvas, 844, 390, Path.Combine(output, $"Junction-drag-844-{language}.png"));
                            });
                            Check(!filter.Previewing && station.Sample == inventory.GetSlotValue(11) && inventory.GetSlotCount(11) == 7, "Filter took a plate.");
                            Layout(844, 390);
                            Draw(canvas, 844, 390, Path.Combine(output, $"Junction-stock-844-{language}.png"));
                            Layout(1280, 720);
                            Drag(target, filter);
                            Check(station.Sample == GraniteBlock.Index && station.Count == 1, "Deck sample moved the workpiece.");
                            Click("ClearFilter");
                        }
                        Drag(target, dest, () => { station.Clear(); station.TryLoad(GraniteBlock.Index, 0); });
                        Check(station.Busy && inventory.GetSlotCount(18) == 0, "Drag took a different arriving piece.");
                        owner.Input.Tap = owner.Input.Press = Center(target);
                        Tick();
                        owner.Input.Tap = null;
                        owner.Input.Hold = Center(target);
                        Tick();
                        owner.Input.Clear();
                        Check(input.SplitSourceInventory == target.m_inventory, "Native long press did not select the deck.");
                        station.Clear();
                        station.TryLoad(GraniteBlock.Index, 0);
                        owner.Input.Click = new Segment2(Center(dest), Center(dest));
                        Tick();
                        owner.Input.Clear();
                        Check(input.SplitSourceInventory == null && station.Count == 1 && inventory.GetSlotCount(18) == 0,
                            "A stale split took replacement stock.");
                        Drag(target, dest);
                        Check(!station.Busy && inventory.GetSlotValue(18) == GraniteBlock.Index && inventory.GetSlotCount(18) == 1,
                            "Workpiece did not land in the requested slot.");
                        var spare = dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.17");
                        Drag(bag, spare, mode: DragMode.SingleItem);
                        Check(inventory.GetSlotCount(17) == 1 && inventory.GetSlotCount(10) == 14, "Bag did not split the stack.");
                        if (kind == Part.Breaker) {
                            station.TryLoad(GraniteBlock.Index, 0);
                            station.Count = 2;
                            var empty = dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.16");
                            Drag(target, empty, mode: DragMode.SingleItem);
                            Check(station.Count == 1 && inventory.GetSlotCount(16) == 1, "Split take lost the second output.");
                            station.Clear();
                        }
                        Layout(496,280);
                        Click("NextPage");
                        Layout(496,280);
                        Check(!bag.IsVisibleGlobal && dialog.Children.Find<InventorySlotWidget>("Workshop.Bag.24").IsVisibleGlobal,
                            "Bag page did not change.");
                        Click("PreviousPage");
                        Layout(1280,720);
                    }
                    void Layout(int width, int height) {
                        float factor = (float)width * backdrop.Height / (height * backdrop.Width);
                        var crop = new Vector2(Math.Min(1, factor), Math.Min(1, 1 / factor));
                        photo.Subtexture = new Subtexture(backdrop, (Vector2.One - crop) / 2, (Vector2.One + crop) / 2);
                        quickbar.IsVisible = width >= 840 && height >= 500;
                        dialog.Update();
                        for (int i = 0; i < 3; i++) Widget.LayoutWidgetsHierarchy(canvas, new(width,height));
                        foreach (var item in quickbar.AllChildren.OfType<InventorySlotWidget>()) {
                            item.m_gameWidget = game;
                            item.m_dragHostWidget = hudDrag;
                        }
                        var header = dialog.Children.Find<CanvasWidget>("BagHeader", false);
                        if (header != null) {
                            var inventoryGrid = dialog.Children.Find<GridPanelWidget>("InventoryGrid");
                            Check(inventoryGrid.GlobalBounds.Min.Y >= header.GlobalBounds.Max.Y &&
                                inventoryGrid.GlobalBounds.Max.Y <= dialog.GlobalBounds.Max.Y &&
                                inventoryGrid.GlobalBounds.Min.X >= header.GlobalBounds.Min.X &&
                                inventoryGrid.GlobalBounds.Max.X <= header.GlobalBounds.Max.X,
                                $"Bag cells overlap header or frame at {width}x{height} {kind}");
                            Check(dialog.AllChildren.OfType<InventorySlotWidget>().All(t => t.m_inventory != inventory || t.m_slotIndex >= 10),
                                "Duplicate quickbar slot.");
                        }
                        Check(dialog.GlobalBounds.Min.X >= 0 && dialog.GlobalBounds.Min.Y >= 0 &&
                            dialog.GlobalBounds.Max.X <= width && dialog.GlobalBounds.Max.Y <= height,
                            $"Panel outside viewport {kind} {width} {dialog.GlobalBounds.Min} {dialog.GlobalBounds.Max}");
                        foreach (var slot in dialog.AllChildren.OfType<InventorySlotWidget>().Where(w => w.IsVisibleGlobal)) {
                            Check(slot.ActualSize.X >= 48 && slot.ActualSize.Y >= 48 &&
                                slot.GlobalBounds.Min.X >= 0 && slot.GlobalBounds.Min.Y >= 0 &&
                                slot.GlobalBounds.Max.X <= width && slot.GlobalBounds.Max.Y <= height &&
                                dialog.HitTestGlobal(Center(slot)) == slot, $"Bad inventory target {kind} {slot.Name} {width}x{height} {slot.GlobalBounds.Min} {slot.GlobalBounds.Max}");
                        }
                        foreach (var key in dialog.AllChildren.OfType<ClickableWidget>().Where(w => w.IsVisibleGlobal)) {
                            var bounds = key.GlobalBounds;
                            Check(key.SoundName == "Audio/UI/ButtonClick", "Missing host click sound on " + key.Name);
                            var sign = key.ParentWidget.Children.Find<RectangleWidget>("Sign");
                            var caption = key.ParentWidget.Children.Find<LabelWidget>("Caption");
                            if (key.IsEnabled && sign.IsVisible && caption.IsVisible) {
                                Check(dialog.HitTestGlobal(Center(sign)) == key && dialog.HitTestGlobal(Center(caption)) == key &&
                                    sign.GlobalBounds.Max.X <= caption.GlobalBounds.Min.X + .1f &&
                                    caption.GlobalBounds.Max.X <= bounds.Max.X + .1f, $"Action legend collision {kind} {width} {key.Name}");
                                legends++;
                            }
                            Check(key.ActualSize.X >= 47.99f && key.ActualSize.Y >= 47.99f && bounds.Min.X >= 0 &&
                                bounds.Min.Y >= 0 && bounds.Max.X <= width && bounds.Max.Y <= height &&
                                (!key.IsEnabled || dialog.HitTestGlobal(Center(key)) == key),
                                $"Bad target {key.Name} {kind} {width} {bounds.Min} {bounds.Max}");
                        }
                        foreach (var label in dialog.AllChildren.OfType<LabelWidget>().Where(l => l.IsVisibleGlobal && !string.IsNullOrEmpty(l.Text))) {
                            LabelWidget sample = new() { Text = label.Text, FontScale = label.FontScale };
                            sample.Measure(new Vector2(2000,200));
                            bool longItem = label.Name == "Description" && label.Text != WorkshopBlock.Label("UiDragStock") &&
                                label.Text != WorkshopBlock.Label("UiDragSample") && label.Text != WorkshopBlock.Label("BtnCopyOnly");
                            if (sample.DesiredSize.X > label.ActualSize.X + .1f && !longItem || sample.DesiredSize.Y > label.ActualSize.Y + .1f)
                                overflow.Add($"{kind} {width} {label.Text} {sample.DesiredSize} > {label.ActualSize}");
                        }
                        layouts++;
                    }
                }
            }
            if (overflow.Count > 0) throw new InvalidOperationException("Clipped labels:\n" + string.Join("\n", overflow));
            Console.WriteLine($"PASS {drags} native inventory drags including HUD quickbar, split stacks, sample replacement, paging and moving stock.");
            Console.WriteLine($"PASS {legends} icon and text hit checks, host click sound bindings and stable start/stop coordinates.");
            Console.WriteLine($"PASS {layouts} settings layouts, {panels.Length} panel parts, two languages, 48-unit touch targets, player-local hit tests, stock race, both screwdriver modes, native ToggleInventory, Back and dismissal.");
        } finally { ScreensManager.RootWidget = previous; }
    }

    static void Check(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
    static Vector2 Center(Widget widget) => (widget.GlobalBounds.Min + widget.GlobalBounds.Max) / 2;
    static void Draw(Widget canvas, int width, int height, string? path = null) {
        using var target = new RenderTarget2D(width, height, 1, ColorFormat.Rgba8888, DepthFormat.Depth24Stencil8);
        Display.RenderTarget = target;
        Display.Viewport = new(0, 0, width, height);
        Display.ScissorRectangle = new(0, 0, width, height);
        Display.Clear(new Color(20, 24, 29), 1, 0);
        Widget.DrawWidgetsHierarchy(canvas);
        if (path != null) RenderTarget2D.Save(target, path, ImageFileFormat.Png, true);
        Display.RenderTarget = null;
    }
}
