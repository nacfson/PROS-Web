using System.Text.Json.Serialization;

namespace Pros.Server.Simulation;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TrainPhase
{
    [JsonStringEnumMemberName("none")]
    None,
    [JsonStringEnumMemberName("warning")]
    Warning,
    [JsonStringEnumMemberName("moving")]
    Moving,
}

public sealed class WindEventState
{
    public bool Active { get; set; }
    public int Direction { get; set; } // -1 or +1
    public float RemainingTime { get; set; }

    public void Reset()
    {
        Active = false;
        Direction = 0;
        RemainingTime = 0f;
    }
}

public sealed class TrainEventState
{
    public TrainPhase Phase { get; set; } = TrainPhase.None;
    public float Y { get; set; }
    public float X { get; set; }
    public int Direction { get; set; } // -1 or +1
    public float Timer { get; set; }
    public HashSet<string> HitPlayerIds { get; } = new();

    public void Reset()
    {
        Phase = TrainPhase.None;
        Y = 0f;
        X = 0f;
        Direction = 0;
        Timer = 0f;
        HitPlayerIds.Clear();
    }
}
