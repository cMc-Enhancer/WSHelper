namespace WSHelper
{
    // Snapshot the selected seconds so changing one setting adjusts only its
    // active notice, without restarting the original countdown.
    internal sealed class ChatRule
    {
        public readonly string Word;
        public readonly int DebuffId;
        public readonly long Duration;

        public ChatRule(ChatDebuff status)
        {
            Word=status.Name;
            DebuffId=status.Id;
            Duration=status.Seconds*1000L;
        }

        public bool SameKey(ChatRule other) {return DebuffId==other.DebuffId;}
    }
}
