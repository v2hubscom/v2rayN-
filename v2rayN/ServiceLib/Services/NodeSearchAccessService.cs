namespace ServiceLib.Services;

public sealed class NodeSearchAccessService(string usagePath)
{
    public const int FreeSearchLimit = 3;
    private static readonly SemaphoreSlim _usageLock = new(1, 1);

    public async Task<bool> RequestAccessAsync(Func<Task<bool>> hasSubscription, Func<Task<bool>> purchase)
    {
        if (await TryConsumeFreeSearchAsync())
        {
            return true;
        }

        if (await hasSubscription())
        {
            return true;
        }

        // A completed checkout is not proof of an active subscription.
        return await purchase() && await hasSubscription();
    }

    private async Task<bool> TryConsumeFreeSearchAsync()
    {
        await _usageLock.WaitAsync();
        try
        {
            using var stream = new FileStream(usagePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var used = stream.Length == 0 ? 0 : stream.ReadByte();
            if (stream.Length > 1 || used < 0 || used > FreeSearchLimit)
            {
                throw new InvalidDataException(ResUI.NodeSearchTrialInvalid);
            }
            if (used == FreeSearchLimit)
            {
                return false;
            }

            stream.Position = 0;
            stream.WriteByte((byte)(used + 1));
            stream.Flush(flushToDisk: true);
            return true;
        }
        finally
        {
            _usageLock.Release();
        }
    }
}
