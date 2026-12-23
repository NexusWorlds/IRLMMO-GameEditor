using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal sealed class DungeonEditHistory(DungeonDefinition initial)
{
    private const int MaxUndoSteps = 50;
    private sealed record Step(byte[] Data)
    {
        internal string? OtherMap;
        internal Guid Pair;
    }
    private readonly List<Step> states = [new(Capture(initial))];
    internal object CurrentStep=>states[position];
    internal void PairWith(string other,Guid pair){
        states[position].OtherMap=other;states[position].Pair=pair;
    }
    internal (string Map,Guid Pair)? Related(bool forward){
        int index=forward?position+1:position;
        if(index<=0||index>=states.Count||states[index].OtherMap is not {} other)return null;
        return (other,states[index].Pair);
    }
    private int position;

    internal bool CanUndo => position > 0;
    internal bool CanRedo => position + 1 < states.Count;

    internal void Record(DungeonDefinition dungeon)
    {
        var state = Capture(dungeon);
        if (state.AsSpan().SequenceEqual(states[position].Data))
            return;

        states.RemoveRange(position + 1, states.Count - position - 1);
        states.Add(new(state));
        if (states.Count > MaxUndoSteps + 1)
            states.RemoveAt(0);
        position = states.Count - 1;
    }

    internal DungeonDefinition? Undo() => CanUndo ? Restore(--position) : null;
    internal DungeonDefinition? Redo() => CanRedo ? Restore(++position) : null;

    private static byte[] Capture(DungeonDefinition dungeon)
    {
        using var data = new MemoryStream();
        using (var compressed = new BrotliStream(data, CompressionLevel.Fastest, leaveOpen: true))
            JsonSerializer.Serialize(compressed, dungeon);
        return data.ToArray();
    }

    private DungeonDefinition Restore(int index)
    {
        using var data = new MemoryStream(states[index].Data);
        using var compressed = new BrotliStream(data, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<DungeonDefinition>(compressed)!;
    }
}
