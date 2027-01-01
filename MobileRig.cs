using Engine;
using Game;
using SCIENEW.ProductionIO;
using TemplatesDatabase;

namespace OpenWorkshop;

// Tools and chests use the same local frame on a translating set, pivot or vehicle.
// Native moving sets own their block entities. Other poses carry actual chest slots
// in the saved assembly and only hand them back when it becomes terrain again.
internal sealed class MobileRig {
    readonly List<MovingBlock> m_chests=[];
    readonly List<(Station Tool,Point3 Cell)> m_contacts=[];
    readonly Dictionary<Point3,ComponentChest> m_cargo=[];
    public readonly List<Station> Parts=[];
    public bool Enabled=true;
    public bool StationaryPower;
    public bool Started;
    float m_cycle;
    ComponentChest[] m_boxes=[];

    public MobileRig(IEnumerable<MovingBlock> blocks) {
        foreach (var b in blocks) {
            if (Terrain.ExtractContents(b.Value)==ChestBlock.Index) m_chests.Add(b);
            if (Terrain.ExtractContents(b.Value)!=WorkshopBlock.Index) continue;
            var kind=WorkshopBlock.Kind(b.Value);
            if (kind==Part.Carrier || kind.IsMobileTool())
                Parts.Add(new Station(b.Offset,kind,WorkshopBlock.Face(b.Value)));
        }
    }

    public ComponentChest? ChestAt(Point3 p) => m_cargo.GetValueOrDefault(p);

    public void Attach(Point3 p,ComponentChest chest) {
        m_cargo.Add(p,chest);
        m_boxes=m_cargo.Values.ToArray();
    }

    public void Pose(float distance) {
        foreach (var s in Parts) s.Turns=distance;
    }

    public void Stroke(Point3 origin,MobileWork work) {
        var boxes=m_chests.Select(work.MovingChest).OfType<ComponentChest>().ToArray();
        work.Stroke(origin,Parts,boxes);
    }

    // Sample the tip, not the chassis centre. Both ends are accepted poses, never a
    // prediction of the next tick. The previous endpoint is implicit in the saved pose.
    public void Move(Matrix from,Matrix to,float dt,MobileWork work) {
        if (Parts.Count==0 || dt<=0) return;
        if (from==to) {
            foreach (var s in Parts) s.Speed=0;
            return;
        }
        m_contacts.Clear();
        foreach (var s in Parts) {
            var local=new Vector3(s.Kind==Part.Mill || s.Kind==Part.Carrier ? s.Position : s.Forward);
            var a=Vector3.Transform(local,from);
            var b=Vector3.Transform(local,to);
            float travel=Vector3.Distance(a,b);
            s.Speed=Enabled ? travel/dt : 0;
            if (!Enabled) { s.ToolReach=false; continue; }
            s.Turns+=travel;
            if (!s.Kind.IsMobileTool()) continue;
            var previous=Terrain.ToCell(a);
            if (s.Kind==Part.Tiller) {
                s.ToolReach=to.Up.Y>.999f && work.CanReach(Terrain.ToCell(b));
                if (from.Up.Y<.999f || to.Up.Y<.999f) continue;
            }
            if (!Started) m_contacts.Add((s,previous));
            // Cross exact voxel faces. Sampling every few centimetres can miss
            // an arbitrarily short segment near a corner during a steering turn.
            var end=Terrain.ToCell(b);
            var d=b-a;
            int x=Math.Sign(d.X),y=Math.Sign(d.Y),z=Math.Sign(d.Z);
            static float Next(int cell,float a,float d,int sign) =>
                sign==0 ? float.PositiveInfinity : (cell+(sign>0 ? 1 : 0)-a)/d;
            while (previous!=end) {
                float tx=previous.X==end.X ? float.PositiveInfinity : Next(previous.X,a.X,d.X,x);
                float ty=previous.Y==end.Y ? float.PositiveInfinity : Next(previous.Y,a.Y,d.Y,y);
                float tz=previous.Z==end.Z ? float.PositiveInfinity : Next(previous.Z,a.Z,d.Z,z);
                float t=Math.Min(tx,Math.Min(ty,tz));
                if (tx==t) previous.X+=x;
                if (ty==t) previous.Y+=y;
                if (tz==t) previous.Z+=z;
                m_contacts.Add((s,previous));
            }
        }
        Started=true;
        work.Apply(m_contacts,m_boxes);
    }

    public void Idle(Matrix pose,float dt,MobileWork work) {
        if (Parts.Count==0) return;
        bool powered=Enabled && StationaryPower;
        foreach (var s in Parts) {
            s.Speed=powered ? 1 : 0;
            if (powered) s.Turns+=dt;
            if (s.Kind==Part.Tiller) s.ToolReach=powered && work.CanReach(Terrain.ToCell(Vector3.Transform(new Vector3(s.Forward),pose)));
        }
        if (!powered) return;
        m_cycle+=dt;
        if (m_cycle<1) return;
        m_cycle-=1;
        m_contacts.Clear();
        foreach (var s in Parts)
            if (s.Kind.IsMobileTool()) m_contacts.Add((s,Terrain.ToCell(Vector3.Transform(new Vector3(s.Forward),pose))));
        work.Apply(m_contacts,m_boxes);
    }

    public void Save(ValuesDictionary data) {
        if (Parts.Count==0) return;
        var rig=new ValuesDictionary();
        rig.SetValue("Started",Started);
        rig.SetValue("Enabled",Enabled);
        rig.SetValue("Power",StationaryPower);
        rig.SetValue("Cycle",m_cycle);
        var cargo=new ValuesDictionary();
        foreach (var (p,chest) in m_cargo) {
            var box=new ValuesDictionary();
            box.SetValue("Offset",p);
            box.SetValue("Size",chest.SlotsCount);
            for (int i=0;i<chest.SlotsCount;i++) {
                int count=chest.GetSlotCount(i);
                if (count<=0) continue;
                box.SetValue("Value"+i,chest.GetSlotValue(i));
                box.SetValue("Count"+i,count);
            }
            cargo.SetValue(cargo.Count.ToString(),box);
        }
        rig.SetValue("Cargo",cargo);
        for (int i=0;i<Parts.Count;i++) rig.SetValue("Phase"+i,Parts[i].Turns);
        data.SetValue("Rig",rig);
    }

    public void Restore(ValuesDictionary data) {
        if (data.GetValue<ValuesDictionary?>("Rig",null) is not { } rig) return;
        Started=rig.GetValue<bool>("Started");
        Enabled=rig.GetValue<bool>("Enabled");
        StationaryPower=rig.GetValue<bool>("Power");
        m_cycle=rig.GetValue<float>("Cycle");
        foreach (var entry in rig.GetValue<ValuesDictionary>("Cargo")) {
            var box=(ValuesDictionary)entry.Value;
            var chest=new ComponentChest();
            int size=box.GetValue<int>("Size");
            for (int i=0;i<size;i++)
                chest.m_slots.Add(new() { Value=box.GetValue("Value"+i,0), Count=box.GetValue("Count"+i,0) });
            Attach(box.GetValue<Point3>("Offset"),chest);
        }
        for (int i=0;i<Parts.Count;i++) Parts[i].Turns=rig.GetValue("Phase"+i,0f);
    }
}

// No item enters a private buffer. Reserve the entire result in the destination
// before removing a source item or making a change to the terrain.
internal static class MobileStock {
    static int Reserve(IInventory dest,int value,int count,int consumed=-1) {
        if (value==0 || count<1) return -1;
        int empty=-1;
        foreach (int slot in WorkshopWorld.Slots(dest,ProductionSlotKind.Input)) {
            if ((uint)slot>=dest.SlotsCount) continue;
            int held=dest.GetSlotCount(slot)-(slot==consumed ? 1 : 0);
            if (held+count>dest.GetSlotCapacity(slot,value)) continue;
            if (held==0) { if (empty<0) empty=slot; }
            else if (dest.GetSlotValue(slot)==value) return slot;
        }
        return empty;
    }

    public static bool Transfer(IInventory? from,IInventory? to,Func<int,bool>? keep=null) {
        if (from==null || to==null || from==to) return false;
        foreach (int slot in WorkshopWorld.Slots(from,ProductionSlotKind.Output)) {
            if ((uint)slot>=from.SlotsCount || from.GetSlotCount(slot)<1) continue;
            int value=from.GetSlotValue(slot);
            if (keep?.Invoke(value)==true) continue;
            int target=Reserve(to,value,1);
            if (target<0 || from.RemoveSlotItems(slot,1)!=1) continue;
            to.AddSlotItems(target,value,1);
            return true;
        }
        return false;
    }

    static FormingJob? Recipe(int item,Func<Part,int,FormingJob?> match) =>
        match(Part.Platen,item) ?? match(Part.Breaker,item);
    public static bool Feedstock(int item) => Recipe(item,WorkshopWorld.Lookup) is { } job && job.Product!=item;

    public static bool Mill(ComponentChest chest,Func<Part,int,FormingJob?> match) {
        for (int i=0;i<chest.SlotsCount;i++) {
            if (chest.GetSlotCount(i)<1) continue;
            int item=chest.GetSlotValue(i);
            var result=Recipe(item,match);
            if (result is not { } job || job.Product==item) continue;
            int target=Reserve(chest,job.Product,job.Count,i);
            if (target<0 || chest.RemoveSlotItems(i,1)!=1) continue;
            chest.AddSlotItems(target,job.Product,job.Count);
            return true;
        }
        return false;
    }

    public static bool Harvest(ComponentChest[] boxes,BlockDropValue drop,Func<bool> remove) {
        foreach (var chest in boxes) {
            int slot=Reserve(chest,drop.Value,drop.Count);
            if (slot<0) continue;
            if (!remove()) return false;
            chest.AddSlotItems(slot,drop.Value,drop.Count);
            return true;
        }
        return false;
    }
}

internal sealed class MobileWork(SubsystemTerrain terrain,SubsystemBlockEntities? entities,
    Func<Point3,int?> read,Action<Point3,int> change) {
    readonly List<BlockDropValue> m_drops=[];
    readonly List<(Station Tool,Point3 Cell)> m_stroke=[];
    public ComponentChest? MovingChest(MovingBlock block) =>
        entities?.GetBlockEntity(block)?.Entity.FindComponent<ComponentChest>();
    public IInventory? Inventory(Point3 p) => entities?.GetBlockEntity(p)?.Entity.FindComponent<IInventory>();

    static bool Rock(int id) => id==GraniteBlock.Index || id==LimestoneBlock.Index || id==BasaltBlock.Index ||
        id==SandstoneBlock.Index || id==IronOreBlock.Index || id==CopperOreBlock.Index || id==CoalOreBlock.Index;

    bool Replace(Point3 p,int before,int after) {
        if (read(p)!=before) return false;
        change(p,after);
        return read(p) is { } value && Terrain.ReplaceLight(value,0)==after;
    }

    public bool CanReach(Point3 p) =>
        read(p) is { } front && Terrain.ExtractContents(front)==0 &&
        read(p-Point3.UnitY) is { } above && Terrain.ExtractContents(above)==0;

    public bool Work(Station tool,Point3 origin,ComponentChest[] boxes) => WorkCell(tool,origin+tool.Forward,boxes);

    public void Apply(List<(Station Tool,Point3 Cell)> contacts,ComponentChest[] boxes) {
        foreach (var (tool,p) in contacts)
            if (tool.Kind!=Part.Mill) WorkCell(tool,p,boxes);
        foreach (var (tool,p) in contacts)
            if (tool.Kind==Part.Mill) WorkCell(tool,p,boxes);
    }

    bool WorkCell(Station tool,Point3 p,ComponentChest[] boxes) {
        if (tool.Kind==Part.Mill) return boxes.Any(c=>MobileStock.Mill(c,WorkshopWorld.Lookup));
        if (read(p) is not { } value) return false;
        int id=Terrain.ExtractContents(value);
        if (tool.Kind==Part.Grab) {
            var source=Inventory(p);
            return boxes.Any(c=>MobileStock.Transfer(source,c));
        }
        if (tool.Kind==Part.Tiller) {
            if (!CanReach(p)) return false;
            p-=Point3.UnitY*2;
            if (read(p) is not { } soil) return false;
            int ground=Terrain.ExtractContents(soil);
            return (ground==DirtBlock.Index || ground==GrassBlock.Index) && Replace(p,soil,SoilBlock.Index);
        }
        if (boxes.Length==0 || !(tool.Kind==Part.Drill && Rock(id) && Terrain.ExtractData(value)==0 ||
            tool.Kind==Part.Saw && StructureAssembly.IsLog(id))) return false;
        m_drops.Clear();
        BlocksManager.Blocks[id].GetDropValues(terrain,value,0,3,m_drops,out _);
        // Experience is not a cargo stack. A random XP roll must not leave a hole
        // in a row of drilled cells. Still reject multiple physical byproducts.
        m_drops.RemoveAll(d=>Terrain.ExtractContents(d.Value)==ExperienceBlock.Index);
        return m_drops.Count==1 && MobileStock.Harvest(boxes,m_drops[0],()=>Replace(p,value,0));
    }

    public void Stroke(Point3 origin,List<Station> tools,ComponentChest[] boxes) {
        // Feed before forming, then dispatch. Slot order is stable across save/load.
        m_stroke.Clear();
        foreach (var s in tools)
            if (s.Kind.IsMobileTool()) m_stroke.Add((s,origin+s.Forward));
        Apply(m_stroke,boxes);
        // The first slot often still holds unprocessed ingots on a short run.
        Func<int,bool>? reserve=tools.Any(s=>s.Kind==Part.Mill) ? MobileStock.Feedstock : null;
        foreach (var s in tools) {
            if (s.Kind!=Part.ItemDock) continue;
            var p=s.Position-Layout.Steps[s.Face];
            if (read(p)==null) continue;
            var dest=Inventory(p);
            foreach (var chest in boxes)
                if (MobileStock.Transfer(chest,dest,reserve)) break;
        }
    }
}
