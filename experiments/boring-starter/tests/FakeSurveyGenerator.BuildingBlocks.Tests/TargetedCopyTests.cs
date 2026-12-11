using Azure.Messaging.ServiceBus;
using FakeSurveyGenerator.Messaging;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class TargetedCopyTests
{
    [TestMethod]
    public void For_FirstRedelivery_CopiesTheMessageForOneSubscriptionUnderItsOriginalId()
    {
        var message = Received("first-id", new Dictionary<string, object> { [MessageProperties.InitiatedBy] = "oid-1" });

        var copy = TargetedCopy.For(message, "billing", redeliveryCount: 1);

        Assert.AreNotEqual("first-id", copy.MessageId);
        Assert.AreEqual("orders.order-placed.v1", copy.Subject);
        Assert.AreEqual("order-1", copy.SessionId);
        Assert.AreEqual("application/json", copy.ContentType);
        Assert.AreEqual("""{"orderId":1}""", copy.Body.ToString());
        Assert.AreEqual("oid-1", copy.ApplicationProperties[MessageProperties.InitiatedBy]);
        Assert.AreEqual("billing", copy.ApplicationProperties[MessageProperties.DeliverTo]);
        Assert.AreEqual("first-id", copy.ApplicationProperties[MessageProperties.OriginalMessageId]);
        Assert.AreEqual(1, copy.ApplicationProperties[MessageProperties.RedeliveryCount]);
    }

    [TestMethod]
    public void For_CopyOfACopy_KeepsTheFirstMessagesId()
    {
        var message = Received("second-id", new Dictionary<string, object>
        {
            [MessageProperties.OriginalMessageId] = "first-id",
            [MessageProperties.RedeliveryCount] = 1,
        });

        var copy = TargetedCopy.For(message, "billing", redeliveryCount: 2);

        Assert.AreEqual("first-id", copy.ApplicationProperties[MessageProperties.OriginalMessageId]);
        Assert.AreEqual(2, copy.ApplicationProperties[MessageProperties.RedeliveryCount]);
    }

    [TestMethod]
    public void For_Replay_DropsTheRedeliveryCountAndTheDeadLetterProperties()
    {
        var message = Received("second-id", new Dictionary<string, object>
        {
            [MessageProperties.OriginalMessageId] = "first-id",
            [MessageProperties.RedeliveryCount] = 3,
            ["DeadLetterReason"] = DeadLetterReasons.RetriesExhausted,
        });

        var copy = TargetedCopy.For(message, "billing");

        Assert.IsFalse(copy.ApplicationProperties.ContainsKey(MessageProperties.RedeliveryCount));
        Assert.IsFalse(copy.ApplicationProperties.ContainsKey("DeadLetterReason"));
        Assert.AreEqual("first-id", copy.ApplicationProperties[MessageProperties.OriginalMessageId]);
        Assert.AreEqual("billing", copy.ApplicationProperties[MessageProperties.DeliverTo]);
    }

    [TestMethod]
    public void RedeliveryCountOf_ReadsThePropertyOrZero()
    {
        Assert.AreEqual(0, SubscriptionProcessors.RedeliveryCountOf(Received("id", new Dictionary<string, object>())));
        Assert.AreEqual(2, SubscriptionProcessors.RedeliveryCountOf(Received("id", new Dictionary<string, object> { [MessageProperties.RedeliveryCount] = 2 })));
        Assert.AreEqual(0, SubscriptionProcessors.RedeliveryCountOf(Received("id", new Dictionary<string, object> { [MessageProperties.RedeliveryCount] = "x" })));
    }

    private static ServiceBusReceivedMessage Received(string messageId, IDictionary<string, object> properties) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("""{"orderId":1}"""),
            messageId: messageId,
            sessionId: "order-1",
            subject: "orders.order-placed.v1",
            contentType: "application/json",
            properties: properties);
}
