namespace RadioChatter.Audio
{
    internal static class RadioChannelPolicy
    {
        internal static bool CanStart(bool singleChannel, int activeCount, float now, float nextStart)
        {
            return !singleChannel || (activeCount == 0 && now >= nextStart);
        }
    }
}
