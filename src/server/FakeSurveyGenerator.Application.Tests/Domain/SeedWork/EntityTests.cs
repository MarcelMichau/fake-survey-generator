using AutoFixture;
using FakeSurveyGenerator.Application.Domain.Shared.SeedWork;
using FakeSurveyGenerator.Application.DomainEvents;

namespace FakeSurveyGenerator.Application.Tests.Domain.SeedWork;

public sealed class EntityTests
{
    private readonly Fixture _fixture = new();

    #region Test Entities

    private class TestEntityInt : Entity
    {
        public TestEntityInt() { }

        public TestEntityInt(int id)
        {
            Id = id;
        }
    }

    private class TestEntityString : Entity<string>
    {
        public TestEntityString() { }

        public TestEntityString(string id)
        {
            Id = id;
        }
    }

    private record TestDomainEvent(string EventData) : DomainEvent;

    private class DerivedTestEntityInt(int id) : TestEntityInt(id);

    #endregion

    #region Domain Events Tests

    [Test]
    public async Task GivenNewEntity_WhenInitialized_ThenDomainEventsCollectionIsEmpty()
    {
        var entity = new TestEntityInt();

        await Assert.That(entity.DomainEvents).IsNotNull();
        await Assert.That(entity.DomainEvents.Count).IsEqualTo(0);
    }

    [Test]
    public async Task GivenEntity_WhenDomainEventAdded_ThenEventIsInDomainEventsCollection()
    {
        var entity = new TestEntityInt();
        var domainEvent = new TestDomainEvent(_fixture.Create<string>());

        entity.AddDomainEvent(domainEvent);

        await Assert.That(entity.DomainEvents.Count).IsEqualTo(1);
        await Assert.That(entity.DomainEvents.First()).IsEqualTo(domainEvent);
    }

    [Test]
    public async Task GivenEntityWithDomainEvents_WhenEventRemoved_ThenEventIsNotInCollection()
    {
        var entity = new TestEntityInt();
        var domainEvent1 = new TestDomainEvent(_fixture.Create<string>());
        var domainEvent2 = new TestDomainEvent(_fixture.Create<string>());
        entity.AddDomainEvent(domainEvent1);
        entity.AddDomainEvent(domainEvent2);

        entity.RemoveDomainEvent(domainEvent1);

        await Assert.That(entity.DomainEvents.Count).IsEqualTo(1);
        await Assert.That(entity.DomainEvents.Contains(domainEvent1)).IsFalse();
        await Assert.That(entity.DomainEvents.Contains(domainEvent2)).IsTrue();
    }

    [Test]
    public async Task GivenEntityWithDomainEvents_WhenClearingEvents_ThenAllEventsAreRemoved()
    {
        var entity = new TestEntityInt();
        entity.AddDomainEvent(new TestDomainEvent(_fixture.Create<string>()));
        entity.AddDomainEvent(new TestDomainEvent(_fixture.Create<string>()));

        entity.ClearDomainEvents();

        await Assert.That(entity.DomainEvents.Count).IsEqualTo(0);
    }

    [Test]
    public async Task GivenNullDomainEvent_WhenAddingEvent_ThenArgumentNullExceptionIsThrown()
    {
        var entity = new TestEntityInt();

        await Assert.That(() => entity.AddDomainEvent(null!)).ThrowsException().And.IsTypeOf<ArgumentNullException>();
    }

    [Test]
    public async Task GivenNullDomainEvent_WhenRemovingEvent_ThenArgumentNullExceptionIsThrown()
    {
        var entity = new TestEntityInt();

        await Assert.That(() => entity.RemoveDomainEvent(null!)).ThrowsException().And.IsTypeOf<ArgumentNullException>();
    }

    #endregion

    #region Equality Tests - Generic Entity<TId>

    [Test]
    public async Task GivenTwoGenericEntitiesWithSameId_WhenComparingEquality_ThenEntitiesAreEqual()
    {
        var id = _fixture.Create<string>();
        var entity1 = new TestEntityString(id);
        var entity2 = new TestEntityString(id);

        await Assert.That(entity1.Equals(entity2)).IsTrue();
        await Assert.That(entity1 == entity2).IsTrue();
        await Assert.That(entity1 != entity2).IsFalse();
    }

    [Test]
    public async Task GivenTwoGenericEntitiesWithDifferentIds_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityString(_fixture.Create<string>());
        var entity2 = new TestEntityString(_fixture.Create<string>());

        await Assert.That(entity1.Equals(entity2)).IsFalse();
        await Assert.That(entity1 == entity2).IsFalse();
        await Assert.That(entity1 != entity2).IsTrue();
    }

    [Test]
    public async Task GivenGenericEntityComparedWithNull_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity = new TestEntityString(_fixture.Create<string>());

        await Assert.That(entity.Equals(null)).IsFalse();
        await Assert.That(entity == null).IsFalse();
        await Assert.That(entity != null).IsTrue();
        await Assert.That(null == entity).IsFalse();
        await Assert.That(null != entity).IsTrue();
    }

    [Test]
    public async Task GivenTwoNullGenericEntities_WhenComparingEquality_ThenEntitiesAreEqual()
    {
        TestEntityString? entity1 = null;
        TestEntityString? entity2 = null;

        await Assert.That(entity1 == entity2).IsTrue();
        await Assert.That(entity1 != entity2).IsFalse();
    }

    [Test]
    public async Task GivenTwoGenericEntitiesOfDifferentTypes_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityString("1");
        var entity2 = new TestEntityInt(1);

        // ReSharper disable once SuspiciousTypeConversion.Global
        await Assert.That(entity1.Equals(entity2)).IsFalse();
    }

    [Test]
    public async Task GivenTwoGenericTransientEntities_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityString();
        var entity2 = new TestEntityString();

        await Assert.That(entity1.Equals(entity2)).IsFalse();
    }

    #endregion

    #region Equality Tests - Non-Generic Entity

    [Test]
    public async Task GivenTwoEntitiesWithSameId_WhenComparingEquality_ThenEntitiesAreEqual()
    {
        var id = _fixture.Create<int>();
        var entity1 = new TestEntityInt(id);
        var entity2 = new TestEntityInt(id);

        await Assert.That(entity1.Equals(entity2)).IsTrue();
        await Assert.That(entity1 == entity2).IsTrue();
        await Assert.That(entity1 != entity2).IsFalse();
    }

    [Test]
    public async Task GivenTwoEntitiesWithDifferentIds_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityInt(_fixture.Create<int>());
        var entity2 = new TestEntityInt(_fixture.Create<int>());

        await Assert.That(entity1.Equals(entity2)).IsFalse();
        await Assert.That(entity1 == entity2).IsFalse();
        await Assert.That(entity1 != entity2).IsTrue();
    }

    [Test]
    public async Task GivenEntityComparedWithNull_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity = new TestEntityInt(_fixture.Create<int>());

        await Assert.That(entity.Equals(null)).IsFalse();
        await Assert.That(entity == null).IsFalse();
        await Assert.That(entity != null).IsTrue();
        await Assert.That(null == entity).IsFalse();
        await Assert.That(null != entity).IsTrue();
    }

    [Test]
    public async Task GivenTwoNullEntities_WhenComparingEquality_ThenEntitiesAreEqual()
    {
        TestEntityInt? entity1 = null;
        TestEntityInt? entity2 = null;

        await Assert.That(entity1 == entity2).IsTrue();
        await Assert.That(entity1 != entity2).IsFalse();
    }

    [Test]
    public async Task GivenTwoTransientEntities_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityInt();
        var entity2 = new TestEntityInt();

        await Assert.That(entity1.Equals(entity2)).IsFalse();
    }

    [Test]
    public async Task GivenEntityWithIdAndTransientEntity_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var entity1 = new TestEntityInt(_fixture.Create<int>());
        var entity2 = new TestEntityInt();

        await Assert.That(entity1.Equals(entity2)).IsFalse();
    }

    [Test]
    public async Task GivenEntityAndItsSubclass_WhenComparingEquality_ThenEntitiesAreNotEqual()
    {
        var id = _fixture.Create<int>();
        var entity1 = new TestEntityInt(id);
        var entity2 = new DerivedTestEntityInt(id);

        await Assert.That(entity1.Equals(entity2)).IsFalse();
    }

    #endregion

    #region GetHashCode Tests

    [Test]
    public async Task GivenTwoEntitiesWithSameId_WhenGettingHashCode_ThenHashCodesAreEqual()
    {
        var id = _fixture.Create<int>();
        var entity1 = new TestEntityInt(id);
        var entity2 = new TestEntityInt(id);

        await Assert.That(entity1.GetHashCode()).IsEqualTo(entity2.GetHashCode());
    }

    [Test]
    public async Task GivenTwoEntitiesWithDifferentIds_WhenGettingHashCode_ThenHashCodesAreDifferent()
    {
        var entity1 = new TestEntityInt(_fixture.Create<int>());
        var entity2 = new TestEntityInt(_fixture.Create<int>());

        await Assert.That(entity1.GetHashCode()).IsNotEqualTo(entity2.GetHashCode());
    }

    [Test]
    public async Task GivenTransientEntity_WhenGettingHashCode_ThenHashCodeIsUnique()
    {
        var entity1 = new TestEntityInt();
        var entity2 = new TestEntityInt();

        await Assert.That(entity1.GetHashCode()).IsNotEqualTo(entity2.GetHashCode());
    }

    #endregion
}

