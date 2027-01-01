using Engine;
using Game;

namespace OpenWorkshop;

// A frame can only recruit other frames or a latch bolted to it. Never flood-fill
// ordinary terrain, even when several cargo cells touch the same building.
internal sealed class StructureAssembly(Func<Point3,int?> read) {
    public const int MaxSpan=5;
    // Two projecting gearbox/tool positions on each side of a five-cell chassis.
    public const int ToolSpan=MaxSpan+4;
    public const int MaxCount=32;
    public const int MaxMass=48;
    public const int VehicleMass=64;

    public static bool Is(int? value,Part kind) => value is { } v &&
        Terrain.ExtractContents(v)==WorkshopBlock.Index && WorkshopBlock.Kind(v)==kind;

    internal static bool IsLog(int id) => id==BirchWoodBlock.Index || id==OakWoodBlock.Index || id==MimosaWoodBlock.Index ||
        id==SpruceWoodBlock.Index || id==PoplarWoodBlock.Index;

    public static int Mass(int value) {
        int id=Terrain.ExtractContents(value);
        if (id==WorkshopBlock.Index) return WorkshopBlock.Kind(value) switch {
            Part.Pontoon => 1, Part.Motor => 4, _ when WorkshopBlock.Kind(value).IsVehicle() => 2,
            Part.Carrier => 3, _ when WorkshopBlock.Kind(value).IsMobileTool() => 4,
            Part.Truss => 2, Part.Latch or Part.Platform => 1, _ => 0
        };
        if (id==ChestBlock.Index) return 5;
        if (id==PlanksBlock.Index || id==GlassBlock.Index || id==FramedGlassBlock.Index) return 2;
        if (IsLog(id)) return 3;
        if (id==CobblestoneBlock.Index || id==SandstoneBlock.Index || id==LimestoneBlock.Index ||
            id==StoneBrickBlock.Index || id==BricksBlock.Index) return 4;
        if (id==GraniteBlock.Index || id==BasaltBlock.Index || id==MarbleBlock.Index) return 5;
        return id==IronBlock.Index ? 8 : 0;
    }

    static bool Payload(int value) => Terrain.ExtractContents(value)!=WorkshopBlock.Index &&
        Terrain.ExtractContents(value)!=ChestBlock.Index && Mass(value)>0;

    public PlatformCommand Toggle(Point3 cell,Action<Point3,int> change) {
        if (read(cell) is not { } value || !Is(value,Part.Latch)) return PlatformCommand.NoFrame;
        bool opening=WorkshopBlock.Locked(value);
        if (!opening) {
            Point3 axis=Layout.Steps[WorkshopBlock.Frame(value).Up];
            if (!Is(read(cell-axis),Part.Truss)) return PlatformCommand.NoFrame;
            if (read(cell+axis) is not { } payload) return PlatformCommand.Unknown;
            if (!Payload(payload)) return PlatformCommand.Unsupported;
        }
        int target=Terrain.ReplaceData(value,Terrain.ExtractData(value)^WorkshopBlock.LockBit);
        change(cell,target);
        if (read(cell) is not { } actual || Terrain.ReplaceLight(actual,0)!=Terrain.ReplaceLight(target,0))
            return PlatformCommand.Protected;
        return opening ? PlatformCommand.Released : PlatformCommand.Locked;
    }

    public PlatformCommand Trace(Point3 anchor,out List<MovingBlock> blocks,bool vehicle=false) {
        var collected=new List<MovingBlock>();
        blocks=collected;
        if (read(anchor) is not { } root || !Is(root,Part.Truss)) return PlatformCommand.NoFrame;
        var visited=new HashSet<Point3>();
        var frames=new Queue<Point3>();
        Point3 min=anchor,max=anchor,coreMin=anchor,coreMax=anchor;
        int mass=0;
        PlatformCommand Add(Point3 cell,int value) {
            if (!visited.Add(cell)) return PlatformCommand.Ready;
            min=Point3.Min(min,cell);
            max=Point3.Max(max,cell);
            if (Is(value,Part.Truss)) {
                coreMin=Point3.Min(coreMin,cell);
                coreMax=Point3.Max(coreMax,cell);
            }
            if (visited.Count>MaxCount || max.X-min.X>=ToolSpan || max.Y-min.Y>=MaxSpan || max.Z-min.Z>=ToolSpan ||
                coreMax.X-coreMin.X>=MaxSpan || coreMax.Z-coreMin.Z>=MaxSpan) return PlatformCommand.TooLarge;
            mass+=Mass(value);
            if (mass>(vehicle ? VehicleMass : MaxMass)) return PlatformCommand.Overload;
            collected.Add(new MovingBlock { Offset=cell-anchor,Value=value });
            if (Is(value,Part.Truss) || Is(value,Part.Carrier)) frames.Enqueue(cell);
            return PlatformCommand.Ready;
        }

        Add(anchor,root);
        while (frames.TryDequeue(out var at)) {
            bool carrier=Is(read(at),Part.Carrier);
            if (carrier) {
                var top=at+Point3.UnitY;
                if (read(top) is not { } v) return PlatformCommand.Unknown;
                if (Terrain.ExtractContents(v)==ChestBlock.Index ||
                    Terrain.ExtractContents(v)==WorkshopBlock.Index && WorkshopBlock.Kind(v).IsMobileTool()) {
                    var status=Add(top,v);
                    if (status!=PlatformCommand.Ready) return status;
                } else if (Terrain.ExtractContents(v)!=0) return PlatformCommand.BadMount;
            }
            for (int face=0;face<(carrier ? 4 : 6);face++) {
                var cell=at+Layout.Steps[face];
                if (visited.Contains(cell)) continue;
                if (read(cell) is not { } value) return PlatformCommand.Unknown;
                if (vehicle && Terrain.ExtractContents(value)==WorkshopBlock.Index) {
                    if (!carrier && WorkshopBlock.Kind(value).IsVehicle()) {
                        var mounted=Add(cell,value);
                        if (mounted!=PlatformCommand.Ready) return mounted;
                        continue;
                    }
                }
                if (face<4 && Is(value,Part.Carrier)) {
                    var linked=Add(cell,value);
                    if (linked!=PlatformCommand.Ready) return linked;
                    continue;
                }
                if (carrier) continue;
                bool clamp=Is(value,Part.Latch) && WorkshopBlock.Frame(value).Up==face;
                if (!clamp && !Is(value,Part.Truss)) continue;
                var result=Add(cell,value);
                if (result!=PlatformCommand.Ready) return result;
                if (!clamp || !WorkshopBlock.Locked(value)) continue;
                var cargo=cell+Layout.Steps[face];
                if (read(cargo) is not { } item) return PlatformCommand.Unknown;
                if (!Payload(item)) return PlatformCommand.Unsupported;
                result=Add(cargo,item);
                if (result!=PlatformCommand.Ready) return result;
            }
        }
        return PlatformCommand.Ready;
    }
}
