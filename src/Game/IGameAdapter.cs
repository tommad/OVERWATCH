namespace Overwatch.Game
{
    internal interface IGameAdapter
    {
        bool TryBuildSnapshot(Snapshot snapshot);
    }
}
