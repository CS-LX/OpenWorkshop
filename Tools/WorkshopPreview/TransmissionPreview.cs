using Engine;
using Engine.Graphics;
using Engine.Media;
using Game;
using OpenWorkshop;
using SCIENEW;

// This fixture uses the same engine API and drawing code as the playable add-on.
internal sealed class TransmissionPreview : ILineWorld {
    readonly SubsystemEnginePower m_engines = new();
    readonly ComponentCreativeEngine m_engine = new();
    readonly ComponentAirBlower m_blower;
    readonly EnginePorts m_ports;
    readonly PrimitivesRenderer3D m_batch = new();
    readonly DrawBlockEnvironmentData m_env = new() { Light = 15, Humidity = 8, Temperature = 12 };
    readonly List<Pose> m_poses = [];
    readonly Point3 m_motor = new(-5,0,0);
    readonly Point3 m_consumer = new(0,0,4);
    readonly int m_stock;
    int m_in = 8, m_out;
    readonly string m_folder;
    TransmissionPreview(string folder, int stock) {
        m_folder = folder;
        m_stock = stock;
        m_ports = new EnginePorts(m_engines);
        m_blower = new ComponentAirBlower {
            m_subsystemEnginePower = m_engines,
            m_componentBlockEntity = new ComponentBlockEntity { Coordinates = m_consumer }
        };
        // Only the drive's +X face is live.
        m_engines.Add(new CellFace(m_motor.X,0,0,1),m_engine);
    }
    public bool HasMechanicalPower(Point3 p, int port) => m_ports.Input(p,port);
    public void SetOutlet(Station s, bool connected) => m_ports.SetOutlet(s,connected);
    public FormingJob? Match(Part part, int value) => WorkshopWorld.Lookup(part,value);
    public void Contact(Station bed, bool finished) { }
    public int TakeOne(Point3 p) {
        if (p != new Point3(3,0,-2) || m_in == 0) return 0;
        m_in--;
        return m_stock;
    }
    public bool PutOne(Point3 p,int value) {
        if (p != new Point3(3,0,3)) return false;
        if (value != ItemsBlockManager.GetItemID("SteelPlate")) throw new Exception("Unformed blank");
        m_out++;
        return true;
    }

    public static void Run(string folder,int stock) {
        var preview = new TransmissionPreview(folder,stock);
        VerifyRodCentres();
        preview.EngineAxis();
        preview.Ports();
        preview.Line();
    }

    static void Target(RenderTarget2D target) {
        Display.RenderTarget = target;
        Display.Viewport = new(0,0,target.Width,target.Height);
        Display.ScissorRectangle = new(0,0,target.Width,target.Height);
        Display.Clear(new Color(42,47,51),1,0);
    }
    void Draw(WorkshopLine line, Vector3 aim, Vector3 eye, float width, RenderTarget2D target, string name) {
        m_env.BillboardDirection = -Vector3.Normalize(eye);
        foreach (Station s in line.Stations) {
            Matrix origin = Matrix.CreateTranslation(new Vector3(s.Position));
            BlocksManager.DrawMeshBlock(m_batch, WorkshopMeshes.Body(s.Kind,s.Face), WorkshopMeshes.Skin, Color.White, 1, ref origin,m_env);
            Matrix placement = WorkshopMeshes.Basis(s.Face) * Matrix.CreateTranslation(new Vector3(s.Position)+new Vector3(.5f,0,.5f));
            WorkshopRenderer.DrawMoving(m_batch,s,line,placement,m_env,m_poses);
            if (s.Busy) WorkshopRenderer.DrawItem(m_batch,s,line,m_env);
        }
        var camera = Matrix.CreateLookAt(aim + eye,aim,Vector3.UnitY) *
            Matrix.CreateOrthographic(width,width*target.Height/target.Width,-40,40);
        m_batch.Flush(camera);
        RenderTarget2D.Save(target,Path.Combine(m_folder,name+".png"),ImageFileFormat.Png,true);
    }

    static void VerifyRodCentres() {
        // Check the shipped vertices, including the static core and the two end rings.
        // Two mutually offset parts could meet each other and still miss the engine.
        var centre = new Vector3(.5f);
        var block = (WorkshopBlock)BlocksManager.Blocks[WorkshopBlock.Index];
        foreach (int axis in new[] { 0,1,4 }) {
            Station s = new(default,Part.Rod,axis) { Turns=.137f };
            Vector3 direction = new(Layout.Steps[axis]);
            var bounds = block.GetCustomInteractionBoxes(null!,WorkshopBlock.Make(Part.Rod,axis)).Single();
            if (Vector3.Distance((bounds.Min+bounds.Max)*.5f,centre) > .0001f)
                throw new Exception("Rod selection box is off centre");
            List<Pose> parts = [];
            Motion.PoseParts(s,null,parts);
            var bar = parts.Single(p => p.Name == "RodBar");
            Matrix pose = bar.Matrix * WorkshopMeshes.Basis(axis) * Matrix.CreateTranslation(.5f,0,.5f);
            Check(WorkshopMeshes.Body(Part.Rod,axis),Matrix.Identity,0);
            foreach (int side in new[] {-1,1}) Check(WorkshopMeshes.Get(bar.Name),pose,side);
            void Check(BlockMesh mesh, Matrix transform, int side) {
                var min = new Vector3(float.MaxValue);
                var max = new Vector3(float.MinValue);
                for (int i=0; i<mesh.Vertices.Count; i++) {
                    var vertex = mesh.Vertices.Array[i].Position;
                    if (side!=0 && MathF.Abs(vertex.Z-side*.5f)>.0001f) continue;
                    Vector3 pos = Vector3.Transform(vertex,transform);
                    min = Vector3.Min(min,pos);
                    max = Vector3.Max(max,pos);
                }
                if (min.X>max.X || Vector3.Distance((min+max)*.5f,centre+direction*(side*.5f))>.0001f)
                    throw new Exception($"Shaft misses face centre on axis {axis}, end {side}");
            }
        }
        Console.WriteLine("PASS 3 rod cores, selection boxes and 6 rotating ends centred on the host grid");
    }

    void EngineAxis() {
        // Isolate an engine and its first bearing so nothing occludes the blue socket.
        var line = new WorkshopLine(this);
        for (int x=-4; x<=-2; x++) line.Add(new Station(new(x,0,0), x == -2 ? Part.Flywheel : Part.Rod, 1));
        using var target = new RenderTarget2D(1152,384,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        void Shoot(string name,Vector3 eye) {
            Target(target);
            Matrix m = Matrix.CreateTranslation(new Vector3(m_motor)+new Vector3(.5f));
            int engine = DevicesBlockManager.GetDeviceValue("CreativeEngineDevice",1);
            BlocksManager.Blocks[Terrain.ExtractContents(engine)].DrawBlock(m_batch,engine,Color.White,1,ref m,m_env);
            Draw(line,new(-3f,.5f,.5f),eye,4.48f,target,name);
        }
        line.Advance(WorkshopLine.Step);
        Shoot("engine-axis",new(4,0,7));
        Shoot("engine-oblique",new(5,1.45f,8));
        Display.RenderTarget = null;
    }

    void Ports() {
        using var target = new RenderTarget2D(512,416,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        var line = new WorkshopLine(this);
        Station box = new(default,Part.Shaft,0);
        line.Add(box);
        void Shot(string name, bool under = false, float width = 1.53f) {
            line.Advance(WorkshopLine.Step);
            Target(target);
            Draw(line,new(.5f,width>3 ? .5f : .41f,.5f),under ? new(-4,-4,-5) : new(4,4,5),width,target,name);
        }
        Shot("direct");
        line.SetCoupling(box,Coupling.Distributor);
        Shot("six");
        Shot("under",true);
        for (int i=0;i<6;i++) {
            var step = Layout.Steps[i];
            line.Add(new Station(step,Part.Rod,i));
            line.Advance(WorkshopLine.Step);
            Motion.PoseParts(box,line,m_poses);
            if (m_poses.Count(p => p.Name=="Socket") != 6 || m_poses.Count(p => p.Name=="Blank") != 5-i)
                throw new Exception("Wrong cover count");
            if (i==2) Shot("attached",false,2.88f);
        }
        Shot("all-ports",false,3.76f);
        Shot("all-below",true,3.76f);
        Display.RenderTarget = null;
        Console.WriteLine("PASS all six live sockets, incremental cap removal, separate underside view");
    }

    void Line() {
        var line = new WorkshopLine(this);
        Station Put(Part kind,int x,int z,int face=0) {
            Station part = new(new(x,0,z),kind,face);
            line.Add(part);
            return part;
        }
        var start = Put(Part.Rod,-4,0,1);
        Put(Part.Rod,-3,0,1);
        Put(Part.Flywheel,-2,0,1);
        Put(Part.Rod,-1,0,1);
        var transfer = Put(Part.Shaft,0,0,1);
        Put(Part.Rod,1,0,1);
        Put(Part.Ram,2,0,1);
        Put(Part.Platen,3,0);
        Put(Part.Feeder,3,-1);
        Put(Part.Belt,3,1);
        Put(Part.Belt,3,2);
        Put(Part.Rod,0,1);
        var clutch = Put(Part.Shaft,0,2);
        var outlet = Put(Part.Outlet,0,3);

        using var image = new RenderTarget2D(1008,640,1,ColorFormat.Rgba8888,DepthFormat.Depth24Stencil8);
        void BlockAt(int value, Point3 pos, Color color) {
            Matrix m = Matrix.CreateTranslation(new Vector3(pos)+new Vector3(.5f));
            BlocksManager.Blocks[Terrain.ExtractContents(value)].DrawBlock(m_batch,value,color,1,ref m,m_env);
        }
        void RunTicks(int count) {
            for (int i=0; i<count; i++) line.Advance(WorkshopLine.Step);
        }
        RunTicks(90);
        if (start.Speed <= 0 || m_blower.IsWorking()) throw new Exception("Unconnected side drive");
        for (int f=0; f<192; f++) {
            if (f == 24) line.SetCoupling(transfer,Coupling.Distributor);
            if (f == 85) {
                if (!m_blower.IsWorking() || HasMechanicalPower(m_consumer,2))
                    throw new Exception("IE2 output failed or fed back");
                line.ToggleClutch(clutch);
            }
            if (f == 123) {
                if (m_blower.IsWorking() || start.Speed <= 0) throw new Exception("Branch did not decouple");
                line.ToggleClutch(clutch);
            }
            RunTicks(2);
            Target(image);
            for (int x=-10;x<=9;x++) for (int z=-8;z<=10;z++) {
                Color tint = line.At(new(x,0,z))?.Kind switch {
                    null => Color.White, Part.Rod => new Color(211,211,211), _ => new Color(151,151,151)
                };
                BlockAt(Terrain.MakeBlockValue(BasaltBlock.Index),new(x,-1,z),tint);
            }
            BlockAt(DevicesBlockManager.GetDeviceValue("CreativeEngineDevice",1),m_motor,Color.White);
            BlockAt(DevicesBlockManager.GetDeviceValue("AirBlowerDevice",m_blower.IsWorking() ? 5 : 1),m_consumer,Color.White);
            BlockAt(Terrain.MakeBlockValue(ChestBlock.Index,0,1),new(3,0,-2),Color.White);
            BlockAt(Terrain.MakeBlockValue(ChestBlock.Index,0,0),new(3,0,3),Color.White);
            bool detail = f >= 12 && f<71;
            Draw(line,detail ? new(.27f,.465f,.64f) : new(-.13f,.47f,1.2f),
                detail ? new(4.5f,5,6) : new(6.45f,10.8f,9.25f),detail ? 3.8f : 11.3f,image,$"frame-{f:000}");
        }
        Display.RenderTarget = null;
        RunTicks(1800);
        if (m_in != 0 || m_out != 8 || !m_blower.IsWorking()) throw new Exception("Press or blower did not resume");
        m_engine.m_isPowering = false;
        RunTicks(1);
        if (m_blower.IsWorking() || start.Speed <= 0) throw new Exception("Inertia produced IE2 power");
        m_engine.m_isPowering = true;
        RunTicks(120);
        line.Rotate(outlet,1);
        RunTicks(1);
        if (m_blower.IsWorking() || m_engines.IsPowered(new Point3(1,0,3),out _))
            throw new Exception("A rotated output retained a disconnected input");
        Put(Part.Rod,-1,3,1);
        m_engines.Add(new CellFace(-2,0,3,1),m_engine);
        RunTicks(60);
        if (m_blower.IsWorking() || !m_engines.IsPowered(new Point3(1,0,3),out _))
            throw new Exception("The new input did not power the rotated output");
        line.Remove(outlet.Position);
        if (m_engines.IsPowered(new Point3(1,0,3),out _)) throw new Exception("Orphaned power output");
        Console.WriteLine("PASS IE2 creative engine -> rods -> flywheel -> distributor -> 8 steel plates and IE2 air blower");
        Console.WriteLine("PASS branch clutch, no self-power, motor cutoff, outlet rotation and removal");
    }
}
