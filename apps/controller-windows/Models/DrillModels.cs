namespace ControllerWindows.Models
{
    public enum DrillState
    {
        Idle,
        Anticipation,
        Go,
        Waiting,
        Recovery,
        Finished
    }

    public enum DisplayTarget
    {
        None,
        Left,
        Right,
        Center // E.g., for anticipation cue
    }

    public class DrillResult
    {
        public int RepNumber { get; set; }
        public string TargetNodeId { get; set; } // Expected to hit
        public long TargetDisplayTimestamp { get; set; } // T_start_go
        
        public string HitNodeId { get; set; }
        public long HitTimestamp { get; set; } // Adjusted timestamp T_hit_adjusted_from_sync
        
        public long ReactionTimeMs => HitTimestamp - TargetDisplayTimestamp;
        
        public bool IsSuccess(long targetThreshold) => 
            HitNodeId == TargetNodeId && ReactionTimeMs <= targetThreshold && ReactionTimeMs > 0;
            
        public bool IsFalseStart => ReactionTimeMs <= 0 || HitTimestamp < TargetDisplayTimestamp;
    }
}
