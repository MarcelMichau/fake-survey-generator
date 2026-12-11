using FakeSurveyGenerator.Messaging;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class RelayBackoffTests
{
    [TestMethod]
    public void NextDelay_FailuresInARow_DoublesFromThePollIntervalUpToOneMinute()
    {
        var backoff = new RelayBackoff(TimeSpan.FromSeconds(1));

        var delays = Enumerable.Range(0, 10).Select(_ => backoff.NextDelay().TotalSeconds).ToArray();

        CollectionAssert.AreEqual(new double[] { 1, 2, 4, 8, 16, 32, 60, 60, 60, 60 }, delays);
    }

    [TestMethod]
    public void NextDelay_AfterReset_StartsAgainAtThePollInterval()
    {
        var backoff = new RelayBackoff(TimeSpan.FromMilliseconds(500));
        backoff.NextDelay();
        backoff.NextDelay();

        backoff.Reset();

        Assert.AreEqual(TimeSpan.FromMilliseconds(500), backoff.NextDelay());
    }

    [TestMethod]
    public void NextDelay_ManyFailures_StaysAtTheCap()
    {
        var backoff = new RelayBackoff(TimeSpan.FromMinutes(1));

        for (var i = 0; i < 1_000; i++)
        {
            Assert.AreEqual(RelayBackoff.MaxDelay, backoff.NextDelay());
        }
    }
}
