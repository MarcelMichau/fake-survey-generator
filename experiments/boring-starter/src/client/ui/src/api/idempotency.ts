export const idempotencyHeader = "Idempotency-Key";

export function newIdempotencyKey(): string {
	return crypto.randomUUID();
}
