using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector3 = System.Numerics.Vector3;
using Vector = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace BlockingZones;

public partial class BlockingZonesPlugin
{
    private const float CourtDistance = 2048f;
    private sealed record CourtSpec(int Key, string Slug, int Width, int Depth, int PadOffset, Vector3[] Tops)
    {
        public string Model { get; } = $"models/blockingzones/court/bz_{Slug}.vmdl";
        public string Label { get; } = $"hud.maps.{Slug}";
        public string Name { get; } = $"AIM {char.ToUpperInvariant(Slug[0])}{Slug[1..]}";
    }

    private static CourtSpec? FindCourt(string model)
    {
        foreach (var court in Courts)
            if (court.Model.Equals(model, StringComparison.OrdinalIgnoreCase)) return court;
        return null;
    }

    private MenuModel ModelMaps(CCSPlayerController player)
    {
        var menu = new MenuModel
        {
            Title = T(player, "hud.main.maps"),
            Sub = T(player, "hud.maps.sub"),
            Status = T(player, "hud.maps.hint"),
            Back = T(player, "hud.back")
        };
        foreach (var court in Courts)
        {
            menu.Rows.Add(Row(court.Key, T(player, court.Label), $"{court.Width} × {court.Depth}", NoteStyle.Value));
        }
        return menu;
    }

    private void KeyMaps(CCSPlayerController player, int digit)
    {
        if (digit == 8)
            OpenView(player, Screen.Main);
        else if (Courts.FirstOrDefault(c => c.Key == digit) is { } court)
            StartPreview(player, new PreviewState { Model = court.Model, Name = T(player, court.Label) });
    }

    private static Vector3 Direction(float pitch, float yaw)
    {
        const float radians = MathF.PI / 180f;
        float xy = MathF.Cos(pitch * radians);
        return new Vector3(xy * MathF.Cos(yaw * radians), xy * MathF.Sin(yaw * radians), -MathF.Sin(pitch * radians));
    }

    // The projected centre follows the crosshair even when there is no surface to hit.
    private static Vector? CourtPosition(CCSPlayerController player, float distance)
    {
        if (player.PlayerPawn.Value is not { IsValid: true } pawn || pawn.AbsOrigin is not { } origin) return null;
        float viewZ = pawn.ViewOffset.Z > 0 ? pawn.ViewOffset.Z : 64f;
        var offset = Direction(pawn.EyeAngles.X, pawn.EyeAngles.Y) * distance;
        return new Vector(origin.X + offset.X, origin.Y + offset.Y, origin.Z + viewZ + offset.Z);
    }

    // The two painted pads are on the model's local X axis. Recompute after any edits.
    private static void PrintCourtCoordinates(CCSPlayerController player, BzItem item, int index, CourtSpec court)
    {
        var center = new Vector3(item.Pos[0], item.Pos[1], item.Pos[2] + 8f);
        var offset = Direction(item.Ang[0], item.Ang[1]) * court.PadOffset;
        static string XYZ(Vector3 v) => FormattableString.Invariant($"{v.X:0.##} {v.Y:0.##} {v.Z:0.##}");
        player.PrintToConsole($"[BlockingZones] {court.Name} #{index} | center {XYZ(center)} | blue {XYZ(center - offset)} | orange {XYZ(center + offset)}");
    }

    // Sample the placed entity, not the preview, world geometry or a prop underneath it.
    private static readonly TraceOptions CourtTrace = new()
    {
        InteractsAs = Contents.Player,
        InteractsWith = Masks.PlayerSolid & ~(Contents.Player | Contents.Npc),
        InteractsExclude = Contents.Trigger
    };

    private static string CheckCourtCollision(BzItem item, CourtSpec court)
    {
        if (!item.Closed || item.Entity is not { IsValid: true } entity)
            return $"[BlockingZones] {court.Name}: hidden or missing";

        const float radians = MathF.PI / 180f;
        var transform = Matrix4x4.CreateRotationX(item.Ang[2] * radians)
            * Matrix4x4.CreateRotationY(item.Ang[0] * radians)
            * Matrix4x4.CreateRotationZ(item.Ang[1] * radians)
            * Matrix4x4.CreateTranslation(item.Pos[0], item.Pos[1], item.Pos[2]);
        var mins = new Vector(-16, -16, 0);
        var maxs = new Vector(16, 16, 72);

        Vector World(Vector3 point)
        {
            var p = Vector3.Transform(point, transform);
            return new Vector(p.X, p.Y, p.Z);
        }

        bool Hits(Vector3 from, Vector3 to)
        {
            var result = Trace.TraceHullShape(World(from), World(to), mins, maxs, options: CourtTrace);
            return result.DidHit() && !result.IsAllSolid && SafeHitEntity(result)?.Index == entity.Index;
        }

        bool StandOn(float x, float y, float z) => Hits(new(x, y, z + 32), new(x, y, z - 12));
        int floor = StandOn(0, 0, 0) ? 1 : 0;
        int walls = 0, blocks = 0;
        int end = court.Width / 2 - 12, rail = court.Depth / 2 - 12;
        foreach (int side in new[] { -1, 1 })
        {
            if (StandOn(side * court.PadOffset, 0, 0)) floor++;
            if (Hits(new(side * (end - 84), 0, 48), new(side * end, 0, 48))) walls++;
            if (Hits(new(0, side * (rail - 84), 48), new(0, side * rail, 48))) walls++;
            foreach (var top in court.Tops)
                if (StandOn(side * top.X, side * top.Y, top.Z)) blocks++;
        }
        return $"[BlockingZones] {court.Name} entity={entity.Index} floor={floor}/3 walls={walls}/4 blocks={blocks}/{2 * court.Tops.Length}";
    }
}
