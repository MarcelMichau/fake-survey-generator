# Preserve persistence and serialization boundaries

Keep parameterless constructors where Entity Framework Core or System.Text.Json requires them. A survey's string representation serializes its own state because following the Owner and OwnedSurveys navigation properties would recurse through the same aggregate. Transient entities use runtime identity in hashing while persisted entities use their identifiers.

The equality tests deliberately compare entities with different identifier types to cover the object equality boundary. The IDE inspection suppression keeps that comparison explicit.
