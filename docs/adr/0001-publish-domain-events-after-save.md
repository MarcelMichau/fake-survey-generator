# Publish domain events after a successful save

The EF Core interceptor dispatches queued events after SaveChanges succeeds so handlers observe persisted changes and a failed save leaves events available for retry. Handler failures are logged because the write has already succeeded and returning a failure could prompt a duplicate submission. This is best-effort delivery. A handler that requires guaranteed delivery needs an outbox.
