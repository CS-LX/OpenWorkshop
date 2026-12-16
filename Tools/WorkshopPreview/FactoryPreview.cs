using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using OpenWorkshop;
using SCIENEW;

// A working two-bay workshop. Construct every base through the same hit-face path as a player.
internal sealed partial class FactoryPreview : ILineWorld {
    readonly SubsystemEnginePower m_power = new();
    readonly EnginePorts m_ports;
    readonly WorkshopLine m_line;
    readonly Dictionary<Point3,ComponentCreativeEngine> m_motors = [];
    readonly Dictionary<Point3,ComponentAirBlower> m_blowers = [];
    readonly Dictionary<Point3,ComponentChest> m_inputs = [], m_outputs = [];
    readonly Dictionary<Point3,(int Block,Color Tint)> m_structure = [];
    readonly List<Pose> m_poses = [];
    readonly HashSet<Point3> m_feet = [];
    readonly PrimitivesRenderer3D m_batch = new();
    readonly DrawBlockEnvironmentData m_env = new() { Light = 15, Humidity = 8, Temperature = 12 };
    readonly string m_folder;
    readonly Station m_clutch;
    int m_steel, m_copper;
    const int Stock = 8;

    public bool HasMechanicalPower(Point3 pos,int face) => m_ports.Input(pos,face);
    public void SetOutlet(Station part,bool active) => m_ports.SetOutlet(part,active);
    public FormingJob? Match(Part part,int value) => WorkshopWorld.Lookup(part,value);
    public int TakeOne(Point3 point) => WorkshopWorld.Extract(m_inputs.GetValueOrDefault(point));
    public bool PutOne(Point3 point,int value) {
        if (!m_outputs.TryGetValue(point,out var chest)) return false;
        if (value != ItemsBlockManager.GetItemID(point.X==6 ? "SteelPlate" : "CopperPlate"))
            throw new Exception("Unprocessed or misrouted output");
        return WorkshopWorld.Insert(chest,value);
    }
    public void Contact(Station bed,bool done) {
        if (!done) return;
        if (bed.Position.X==6) m_steel++;
        else m_copper++;
    }

    FactoryPreview(string folder,int steel) {
        m_folder = folder;
        m_ports = new EnginePorts(m_power);
        m_line = new WorkshopLine(this);
        Architecture();
        // Main ring and two return paths. The paired speed changes cancel before the next tee.
        foreach (int x in new[] {0,8,16}) {
            Point3 motor = new(x,0,0);
            var engine = new ComponentCreativeEngine();
            m_motors.Add(motor,engine);
            m_power.Add(new CellFace(x,0,0,4),engine);
            Rod(x,1,0,4);
            Put(Part.Shaft,x,2,0,4,x==0 ? 2 : 0);
            Tee(x,3,0,0);
            Rod(x,4,0,4);
            Put(Part.Flywheel,x,5,0,4,0);
            Tee(x,6,0,5);
        }
        foreach (int x in Enumerable.Range(1,15).Where(x=>x!=8)) {
            if (x is 3 or 13) Tee(x,6,0,5);
            else if (x is 4 or 6 or 10 or 12)
                Put(Part.Shaft,x,6,0,1,5,x is 4 or 12 ? Coupling.Multiply : Coupling.Reduce);
            else if (x is 5 or 11) Put(Part.Flywheel,x,6,0,1,5);
            else Rod(x,6,0,1);
            if (x is 3 or 13) Put(Part.Flywheel,x,3,0,1,0);
            else if (x is 5 or 11) Put(Part.Shaft,x,3,0,1,0);
            else Rod(x,3,0,1);
        }
        // Ceiling bridge. It supplies both drops from either end and from the middle.
        Rod(8,6,1,0);
        Put(Part.Drive,8,6,2,0,5);
        Rod(8,6,3,0);
        Tee(8,6,4,5);
        foreach (int x in new[] {4,5,6,7,9,10,11,12}) {
            if (x is 5 or 11) Put(Part.Flywheel,x,6,4,1,5);
            else if (x is 7 or 9) Put(Part.Shaft,x,6,4,1,5);
            else Rod(x,6,4,1);
        }
        foreach (int side in new[] {0,16}) {
            bool left = side==0;
            int normal = left ? 1 : 3;
            Rod(side,3,1,0);
            Put(Part.Flywheel,side,3,2,0,normal);
            Rod(side,3,3,0);
            Tee(side,3,4,normal);
            Put(Part.Outlet,side,3,5,0,normal);
            Blower(side,3,6);
            Rod(side,2,4,4);
            Put(Part.Outlet,side,1,4,5,normal);
            Blower(side,0,4);

            int x = left ? 3 : 13, dx = left ? 1 : -1;
            int arrow = left ? 1 : 3;
            Rod(x,6,1,0);
            Put(Part.Shaft,x,6,2,0,5);
            Rod(x,6,3,0);
            Tee(x,6,4,5);
            Rod(x,5,4,4);
            Put(Part.Flywheel,x,4,4,5,normal);
            Rod(x,3,4,4);
            Put(Part.Shaft,x,2,4,5,normal,left ? Coupling.Straight : Coupling.Reduce);
            Rod(x,1,4,4);
            Tee(x,0,4,4);
            Rod(x+dx,0,4,1);
            Put(Part.Ram,x+2*dx,0,4,arrow);
            int lane=x+3*dx;
            var supply = new ComponentChest();
            supply.m_slots.Add(new() { Count=Stock, Value=left ? steel : CopperIngotBlock.Index });
            m_inputs.Add(new(lane,0,2),supply);
            Put(Part.Feeder,lane,0,3,0);
            Put(Part.Platen,lane,0,4,0);
            for (int z=5;z<=7;z++) Put(Part.Belt,lane,0,z,0);
            var output = new ComponentChest();
            output.m_slots.Add(new());
            m_outputs.Add(new(lane,0,8),output);
        }
        m_clutch = m_line.At(new(3,2,4))!;
        foreach (var s in m_line.Stations) {
            if (m_structure.ContainsKey(s.Position)) throw new Exception($"Beam intersects {s.Position}");
            if (!s.Kind.HasBase()) continue;
            var foot = s.Position-Layout.Steps[s.Frame.Up];
            if (!m_structure.ContainsKey(foot)) throw new Exception($"Unsupported foot at {s.Position}");
            m_feet.Add(foot);
        }
    }

    void Put(Part kind,int x,int y,int z,int forward,int normal=4,Coupling mode=Coupling.Straight) {
        Point3 pos = new(x,y,z);
        int value = kind.HasBase()
            ? WorkshopBlock.Placement(kind,normal,new Vector3(Layout.Steps[forward]-Layout.Steps[normal]),
                Terrain.MakeBlockValue(StoneBrickBlock.Index),false)
            : WorkshopBlock.Make(kind,forward);
        var frame = WorkshopBlock.Frame(value);
        if (kind.HasBase() && (frame.Up!=normal || frame.Front!=forward)) throw new Exception("Placement disagrees with aim");
        var station = new Station(pos,kind,frame.Front,frame.Up);
        m_line.Add(station);
        if (mode!=Coupling.Straight) m_line.SetCoupling(station,mode);
    }
    void Tee(int x,int y,int z,int normal) =>
        Put(Part.Shaft,x,y,z,normal is 1 or 3 ? 0 : 1,normal,Coupling.Distributor);
    void Rod(int x,int y,int z,int axis) => Put(Part.Rod,x,y,z,axis);
    void Blower(int x,int y,int z) {
        Point3 p = new(x,y,z);
        m_blowers.Add(p,new ComponentAirBlower {
            m_subsystemEnginePower = m_power,
            m_componentBlockEntity = new ComponentBlockEntity { Coordinates=p }
        });
    }

    void Architecture() {
        Color floor = new(190,197,201), beam = new(117,147,164), wall = new(157,169,179);
        Color rail = new(175,192,199), plinth = new(106,130,146);
        void Stone(int x,int y,int z,Color tint,bool brick=false) =>
            m_structure[new(x,y,z)] = (Terrain.MakeBlockValue(brick ? StoneBrickBlock.Index : BasaltBlock.Index),tint);
        for (int x=-1;x<=17;x++) {
            for (int z=-1;z<=10;z++) {
                Color tint = x is 6 or 10 && z>=2 && z<=8 ? plinth : x is 5 or 11 && z>=5 ? rail : floor;
                Stone(x,-1,z,tint);
            }
            for (int y=0;y<=7;y++) Stone(x,y,-1,y<2 ? plinth : y==2 ? rail : wall,y!=2);
            Stone(x,7,0,beam);
        }
        foreach (int side in new[] {-1,17}) {
            for (int y=0;y<=6;y++)
                for (int z=0;z<=6;z++) Stone(side,y,z,wall,true);
            for (int z=0;z<=6;z++) Stone(side,7,z,beam);
        }
        foreach (int x in new[] {2,14}) {
            for (int y=0;y<=7;y++) Stone(x,y,4,y==0 ? rail : beam);
            int lift=x==2 ? 3 : 13;
            for (int z=1;z<=4;z++) Stone(lift,7,z,beam);
        }
        Stone(0,2,1,beam);
        for (int x=3;x<=13;x++) Stone(x,7,4,beam);
        for (int z=1;z<=3;z++) Stone(8,7,z,beam);
    }

    void Step(int ticks) {
        for (int i=0;i<ticks;i++) m_line.Advance(WorkshopLine.Step);
    }
    void Capture(RenderTarget2D target,string name,Vector3 eye,Vector3 aim,float width, bool cutaway = false) {
        Display.RenderTarget = target;
        Display.Viewport = new(0,0,target.Width,target.Height);
        Display.ScissorRectangle = new(0,0,target.Width,target.Height);
        Display.Clear(new Color(26,32,38),1,0);
        m_env.BillboardDirection = Vector3.Normalize(aim-eye);
        void Block(int value,Point3 p,Color tint) {
            Matrix transform = Matrix.CreateTranslation(new Vector3(p)+new Vector3(.5f));
            BlocksManager.Blocks[Terrain.ExtractContents(value)].DrawBlock(m_batch,value,tint,1,ref transform,m_env);
        }
        foreach (var (p,material) in m_structure) {
            if (cutaway && p.Y > 1) continue;
            Color tint = m_feet.Contains(p) ? material.Tint * new Color(205,205,205) : material.Tint;
            Block(material.Block,p,tint);
        }
        // Remove the roof skin for the cutaway overview. Beams and all real supports stay in place.
        if (width<0) {
            for (int x=-1;x<=17;x++)
                for (int z=-1;z<=10;z++) {
                    bool light = (x is 4 or 5 or 11 or 12) && z is 1 or 2 or 3 or 6 or 7 or 8;
                    Block(Terrain.MakeBlockValue(light ? IronBlock.Index : BasaltBlock.Index),new(x,8,z),
                        light ? new Color(195,214,225) : new Color(98,112,126));
                }
            for (int y=0;y<=7;y++)
                for (int z=7;z<=11;z++)
                    foreach (int x in new[]{-1,17}) Block(Terrain.MakeBlockValue(StoneBrickBlock.Index),new(x,y,z),new Color(156,169,179));
        }
        foreach (var p in m_motors.Keys) Block(DevicesBlockManager.GetDeviceValue("CreativeEngineDevice",1),p,Color.White);
        foreach (var (p,fan) in m_blowers) if (!cutaway || p.Y<=1) Block(DevicesBlockManager.GetDeviceValue("AirBlowerDevice",fan.IsWorking()?5:1),p,Color.White);
        foreach (var p in m_inputs.Keys) Block(Terrain.MakeBlockValue(ChestBlock.Index,0,1),p,Color.White);
        foreach (var p in m_outputs.Keys) Block(Terrain.MakeBlockValue(ChestBlock.Index),p,Color.White);
        foreach (var s in m_line.Stations) {
            if (cutaway && s.Position.Y > 1) continue;
            Matrix origin = Matrix.CreateTranslation(new Vector3(s.Position));
            BlocksManager.DrawMeshBlock(m_batch,WorkshopMeshes.Body(s.Kind,s.Frame),WorkshopMeshes.Skin,Color.White,1,ref origin,m_env);
            Matrix world = s.Frame.Basis * Matrix.CreateTranslation(new Vector3(s.Position)+new Vector3(.5f,0,.5f));
            WorkshopRenderer.DrawMoving(m_batch,s,m_line,world,m_env,m_poses);
            if (s.Busy) WorkshopRenderer.DrawItem(m_batch,s,m_line,m_env);
        }
        float aspect = (float)target.Width/target.Height;
        var projection = width>0 ? Matrix.CreateOrthographic(width,width/aspect,-60,60) :
            Matrix.CreatePerspectiveFieldOfView(-width*MathF.PI/180,aspect,.06f,80f);
        m_batch.Flush(Matrix.CreateLookAt(eye,aim,Vector3.UnitY)*projection);
        RenderTarget2D.Save(target,Path.Combine(m_folder,name+".png"),ImageFileFormat.Png,true);
    }

    public static void Run(string folder,int steel,bool stills) {
        var demo = new FactoryPreview(folder,steel);
        demo.Show(stills);
    }
    void Show(bool stills) {
        Step(540);
        Station At(int x,int y,int z) => m_line.At(new(x,y,z))!;
        int stopped = m_line.Stations.Count(s=>s.Speed<=0 || !s.EngineDriven);
        int surfaces = m_line.Stations.Where(s=>s.Kind.HasBase()).Select(s=>s.Frame.Up).Distinct().Count();
        if (stopped!=0 || surfaces!=6 || m_blowers.Values.Any(f=>!f.IsWorking()))
            throw new Exception($"Not fully driven: {stopped} stopped, {surfaces} faces, {m_blowers.Values.Count(b=>b.IsWorking())} fans");
        float speed = At(8,3,0).Speed;
        if (Math.Abs(At(5,6,0).Speed-2*speed)>.001f || Math.Abs(At(11,6,0).Speed-.5f*speed)>.001f)
            throw new Exception("Mismatched ratios on closed circuit");
        Console.WriteLine($"PASS {m_line.Stations.Count()} connected workshop parts, {m_line.Stations.Count(s=>s.Kind.HasBase())} mounted bases on 6 surfaces, 3 motors, 4 blowers");
        Console.WriteLine($"PASS 4 closed transmission loops, loaded shaft speeds {speed*30:0.0}, {speed*60:0.0}, {speed*120:0.0} rpm");
        using var still = new RenderTarget2D(1536,960,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        Capture(still,"hall",new(10.4f,6.2f,26),new(8.5f,3.0f,4.5f),21.35f);
        Capture(still,"inside",new(8.5f,1.85f,10.8f),new(8.5f,3.55f,2.25f),-65);
        Capture(still,"gallery",new(7.3f,2.0f,9.65f),new(7.8f,3.7f,2.6f),-67);
        Capture(still,"tower",new(6.8f,1.75f,7.9f),new(3.9f,3.6f,3.25f),-68);
        Capture(still,"ceiling",new(8.5f,1.55f,6.6f),new(8.5f,6.5f,2.0f),-66);
        Capture(still,"backbone",new(9.7f,4.3f,10),new(8.1f,4.8f,0),-51);
        Capture(still,"overhead",new(8.5f,2.4f,7.5f),new(5.5f,6.15f,2.2f),-52);
        Capture(still,"drop",new(7.7f,2.6f,8.4f),new(3.6f,3.1f,4.4f),-62);
        Capture(still,"bay",new(8.5f,1.55f,9.25f),new(8.5f,.4f,4.4f),-74);
        Capture(still,"side",new(2.2f,2.0f,7.2f),new(.43f,2.7f,3.6f),-63);
        Capture(still,"clutch",new(5.15f,2.36f,5.8f),new(3.5f,2.72f,4.5f),-54);
        Capture(still,"wall",new(6.9f,3.52f,4.3f),new(7.1f,3.8f,.5f),-60);
        Capture(still,"high",new(8.5f,2.5f,5.75f),new(8.5f,6,3.1f),-66);
        using var film = new RenderTarget2D(1152,720,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        int copperBefore=0;
        for (int f=0;f<336;f++) {
            if (f==132) {
                copperBefore=m_copper;
                m_line.ToggleClutch(m_clutch);
            }
            if (f==222) {
                if (At(5,0,4).Speed>.001f || At(11,0,4).Speed<=0 || m_blowers.Values.Any(b=>!b.IsWorking()))
                    throw new Exception("Clutch did not isolate the left press");
                Console.WriteLine($"PASS left press stopped, right press {At(11,0,4).Speed*60:0.0} rpm and all four blowers live");
                m_line.ToggleClutch(m_clutch);
            }
            Step(2);
            if (stills && f is not (118 or 150 or 190 or 296)) continue;
            string name = $"frame-{f:000}";
            if (f<54) Capture(film,name,new(8.5f,1.85f,10.8f-f*.012f),new(8.5f,3.55f,2.25f),-65);
            else if (f<110) Capture(film,name,new(8.5f-(f-54)*.022f,2.35f,7.5f),new(5.5f,6.15f,2.2f),-52);
            else if (f<166) Capture(film,name,new(5.15f,2.36f,5.8f),new(3.5f,2.72f,4.5f),-54);
            else if (f<262) Capture(film,name,new(8.5f,1.55f,9.25f),new(8.5f,.4f,4.4f),-74);
            else if (f<300) Capture(film,name,new(7f+(f-262)*.02f,3.52f,4.3f),new(7.1f,3.8f,.5f),-60);
            else Capture(film,name,new(8.5f,1.85f,10.4f+(f-300)*.011f),new(8.5f,3.55f,2.25f),-65);
        }
        Display.RenderTarget = null;
        Step(5400);
        if (m_outputs.Values.Any(c=>c.GetSlotCount(0)!=Stock) || m_inputs.Values.Any(c=>c.GetSlotCount(0)!=0) ||
            m_steel!=Stock || m_copper!=Stock || m_line.Stations.Any(s=>s.Busy) || m_copper<=copperBefore)
            throw new Exception($"Unbalanced job: {m_steel} steel, {m_copper} copper");
        Console.WriteLine($"PASS restarted left press, {m_steel} steel plates and {m_copper} copper plates delivered to separate chests");
        // Break one feed into the ceiling bridge and require sustained torque through the other paths.
        var bypass = At(3,6,2);
        m_line.ToggleClutch(bypass);
        Step(240);
        if (!At(5,0,4).EngineDriven || !At(11,0,4).EngineDriven || At(5,0,4).Speed<=0 || At(11,0,4).Speed<=0 || m_blowers.Values.Any(b=>!b.IsWorking()))
            throw new Exception("No alternate feed through the bridge");
        Console.WriteLine("PASS opened one ceiling feed, alternate path kept both bays under power");
        m_line.ToggleClutch(bypass);
        Step(30);
        foreach (var engine in m_motors.Values) engine.m_isPowering=false;
        Step(1);
        if (m_blowers.Values.Any(f=>f.IsWorking())) throw new Exception("Feedback after motor cutoff");
        Console.WriteLine("PASS all four blowers off on source cutoff");
    }
}
