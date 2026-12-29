namespace ServiceLib.Tests.Services;

public class NodeSearchAccessServiceTests
{
    [Test]
    public async Task ExactlyThreeStartsAreFreeAndPersistAcrossInstances()
    {
        var path = Path.GetTempFileName();
        try
        {
            var checks = 0;
            var purchases = 0;
            Task<bool> Check() { checks++; return Task.FromResult(false); }
            Task<bool> Purchase() { purchases++; return Task.FromResult(false); }
            for (var index = 0; index < 3; index++)
            {
                await (await new NodeSearchAccessService(path).RequestAccessAsync(Check, Purchase)).Should().BeTrue();
            }
            await checks.Should().BeEqualTo(0);
            await purchases.Should().BeEqualTo(0);
            await (await new NodeSearchAccessService(path).RequestAccessAsync(Check, Purchase)).Should().BeFalse();
            await checks.Should().BeEqualTo(1);
            await purchases.Should().BeEqualTo(1);
            await File.ReadAllBytes(path).Length.Should().BeEqualTo(1);
            await File.ReadAllBytes(path)[0].Should().BeEqualTo((byte)3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ActiveSubscriptionRestoresAccessWithoutBuyingAgain()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [3]);
            var purchases = 0;
            var service = new NodeSearchAccessService(path);
            await (await service.RequestAccessAsync(
                () => Task.FromResult(true),
                () => { purchases++; return Task.FromResult(false); })).Should().BeTrue();
            await purchases.Should().BeEqualTo(0);
            await File.ReadAllBytes(path)[0].Should().BeEqualTo((byte)3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CheckoutMustBeFollowedByAnActiveLicense(bool activeAfterPurchase)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [3]);
            var checks = 0;
            var service = new NodeSearchAccessService(path);
            var granted = await service.RequestAccessAsync(
                () => Task.FromResult(++checks > 1 && activeAfterPurchase),
                () => Task.FromResult(true));
            await granted.Should().BeEqualTo(activeAfterPurchase);
            await checks.Should().BeEqualTo(2);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task InvalidUsageRecordFailsWithoutGrantingAccess()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [4]);
            var failed = false;
            try
            {
                await new NodeSearchAccessService(path).RequestAccessAsync(
                    () => Task.FromResult(true), () => Task.FromResult(true));
            }
            catch (InvalidDataException)
            {
                failed = true;
            }
            await failed.Should().BeTrue();
            await File.ReadAllBytes(path)[0].Should().BeEqualTo((byte)4);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ConcurrentStartsCannotExceedTheFreeLimit()
    {
        var path = Path.GetTempFileName();
        try
        {
            var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() =>
                new NodeSearchAccessService(path).RequestAccessAsync(
                    () => Task.FromResult(false), () => Task.FromResult(false)))));
            await results.Count(result => result).Should().BeEqualTo(3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StoreErrorsDoNotGrantAccessOrResetUsage(bool failDuringPurchase)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [3]);
            var failed = false;
            var purchases = 0;
            try
            {
                await new NodeSearchAccessService(path).RequestAccessAsync(
                    () => failDuringPurchase ? Task.FromResult(false)
                        : Task.FromException<bool>(new IOException("Store unavailable")),
                    () =>
                    {
                        purchases++;
                        return Task.FromException<bool>(new IOException("Purchase unavailable"));
                    });
            }
            catch (IOException)
            {
                failed = true;
            }
            await failed.Should().BeTrue();
            await purchases.Should().BeEqualTo(failDuringPurchase ? 1 : 0);
            await File.ReadAllBytes(path)[0].Should().BeEqualTo((byte)3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task LockedUsageRecordCannotGrantAFreeSearch()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [1]);
            var failed = false;
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                try
                {
                    await new NodeSearchAccessService(path).RequestAccessAsync(
                        () => Task.FromResult(false), () => Task.FromResult(false));
                }
                catch (IOException)
                {
                    failed = true;
                }
            }
            await failed.Should().BeTrue();
            await File.ReadAllBytes(path)[0].Should().BeEqualTo((byte)1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task UnexpectedRecordLengthIsNotTreatedAsANewTrial()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [0, 0]);
            var failed = false;
            try
            {
                await new NodeSearchAccessService(path).RequestAccessAsync(
                    () => Task.FromResult(true), () => Task.FromResult(true));
            }
            catch (InvalidDataException)
            {
                failed = true;
            }
            await failed.Should().BeTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
