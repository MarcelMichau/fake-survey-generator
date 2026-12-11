using FakeSurveyGenerator.Messaging;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class SettlementPolicyTests
{
    private static readonly TimeSpan[] s_intervals = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    [TestMethod]
    public void Decide_HandledOrDuplicate_Completes()
    {
        Assert.IsInstanceOfType<Complete>(Decide(new Handled()).Value);
        Assert.IsInstanceOfType<Complete>(Decide(new Duplicate()).Value);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Decide_Poison_DeadLettersAsPoisonOnEitherKindOfSubscription(bool ordered)
    {
        var settlement = Assert.IsInstanceOfType<DeadLetter>(Decide(new Poison("no such order"), ordered).Value);

        Assert.AreEqual(DeadLetterReasons.Poison, settlement.Reason);
        Assert.AreEqual("no such order", settlement.Description);
    }

    [TestMethod]
    [DataRow(0, 1.0, 1)]
    [DataRow(1, 5.0, 2)]
    [DataRow(2, 15.0, 3)]
    public void Decide_RetryLaterUnordered_SchedulesTheNextInterval(int redeliveryCount, double minutes, int next)
    {
        var settlement = Assert.IsInstanceOfType<ScheduleRedelivery>(Decide(new RetryLater("busy"), redeliveryCount: redeliveryCount).Value);

        Assert.AreEqual(TimeSpan.FromMinutes(minutes), settlement.Delay);
        Assert.AreEqual(next, settlement.RedeliveryCount);
        Assert.AreEqual("busy", settlement.Reason);
    }

    [TestMethod]
    public void Decide_RetryLaterUnorderedIntervalsUsedUp_DeadLettersAsRetriesExhausted()
    {
        var settlement = Assert.IsInstanceOfType<DeadLetter>(Decide(new RetryLater("still busy"), redeliveryCount: 3).Value);

        Assert.AreEqual(DeadLetterReasons.RetriesExhausted, settlement.Reason);
        Assert.AreEqual("still busy", settlement.Description);
    }

    [TestMethod]
    public void Decide_RetryLaterWithAfter_ReplacesTheIntervalButStillCounts()
    {
        var settlement = Assert.IsInstanceOfType<ScheduleRedelivery>(
            Decide(new RetryLater("not yet", After: TimeSpan.FromSeconds(30)), redeliveryCount: 1).Value);

        Assert.AreEqual(TimeSpan.FromSeconds(30), settlement.Delay);
        Assert.AreEqual(2, settlement.RedeliveryCount);
    }

    [TestMethod]
    public void Decide_RetryLaterWithAfterIntervalsUsedUp_StillDeadLetters()
    {
        Assert.IsInstanceOfType<DeadLetter>(Decide(new RetryLater("not yet", After: TimeSpan.FromSeconds(30)), redeliveryCount: 3).Value);
    }

    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(3, 8)]
    [DataRow(5, 32)]
    [DataRow(6, 60)]
    [DataRow(10, 60)]
    public void Decide_RetryLaterOrdered_WaitsDoublingByDeliveryCountUpToAMinuteThenAbandons(int deliveryCount, int seconds)
    {
        var settlement = Assert.IsInstanceOfType<AbandonAfter>(Decide(new RetryLater("busy"), ordered: true, deliveryCount: deliveryCount).Value);

        Assert.AreEqual(TimeSpan.FromSeconds(seconds), settlement.Wait);
    }

    [TestMethod]
    public void Decide_RetryLaterOrderedWithAfter_WaitsThatLongCappedAtAMinute()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(20), Assert.IsInstanceOfType<AbandonAfter>(
            Decide(new RetryLater("busy", After: TimeSpan.FromSeconds(20)), ordered: true).Value).Wait);
        Assert.AreEqual(SettlementPolicy.MaxOrderedWait, Assert.IsInstanceOfType<AbandonAfter>(
            Decide(new RetryLater("busy", After: TimeSpan.FromMinutes(10)), ordered: true).Value).Wait);
    }

    [TestMethod]
    public void Decide_ExceptionUnordered_SchedulesOnTheConfiguredIntervalsWithTheExceptionAsReason()
    {
        var settlement = Assert.IsInstanceOfType<ScheduleRedelivery>(
            SettlementPolicy.Decide(new TimeoutException("SQL timed out"), ordered: false, redeliveryCount: 0, deliveryCount: 1, s_intervals).Value);

        Assert.AreEqual(TimeSpan.FromMinutes(1), settlement.Delay);
        Assert.AreEqual("System.TimeoutException: SQL timed out", settlement.Reason);
    }

    [TestMethod]
    public void Decide_ExceptionIntervalsUsedUp_DeadLettersWithTheDescriptionCut()
    {
        var settlement = Assert.IsInstanceOfType<DeadLetter>(
            SettlementPolicy.Decide(new InvalidOperationException(new string('x', 5_000)), ordered: false, redeliveryCount: 3, deliveryCount: 1, s_intervals).Value);

        Assert.AreEqual(DeadLetterReasons.RetriesExhausted, settlement.Reason);
        Assert.HasCount(SettlementPolicy.MaxDescriptionLength, settlement.Description);
        StringAssert.StartsWith(settlement.Description, "System.InvalidOperationException: xxx");
    }

    [TestMethod]
    public void Decide_ExceptionOrdered_Abandons()
    {
        Assert.IsInstanceOfType<AbandonAfter>(
            SettlementPolicy.Decide(new TimeoutException(), ordered: true, redeliveryCount: 0, deliveryCount: 1, s_intervals).Value);
    }

    private static Settlement Decide(DispatchOutcome outcome, bool ordered = false, int redeliveryCount = 0, int deliveryCount = 1) =>
        SettlementPolicy.Decide(outcome, ordered, redeliveryCount, deliveryCount, s_intervals);
}
