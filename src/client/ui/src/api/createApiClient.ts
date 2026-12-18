import type { ApiRequestOptions } from "./fetchApi";

type ApiResponse<T extends { data: unknown }> = T extends unknown
	? Omit<T, "data"> & { data: T["data"] | undefined }
	: never;

export function createApiClient(send = (request: Request) => fetch(request)) {
	const transport: typeof fetch = (input, init) =>
		send(new Request(input, init));

	return async <Args extends unknown[], Result extends { data: unknown }>(
		operation: (...args: [...Args, ApiRequestOptions]) => Promise<Result>,
		init: RequestInit,
		...args: Args
	): Promise<ApiResponse<Result>> =>
		(await operation(...args, {
			...init,
			transport,
		})) as unknown as ApiResponse<Result>;
}
