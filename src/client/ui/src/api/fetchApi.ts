type ApiRequestOptions = RequestInit & { transport?: typeof fetch };

export async function fetchApi<T>(
	url: string,
	{ transport = globalThis.fetch, ...init }: ApiRequestOptions,
): Promise<T> {
	const response = await transport(url, init);
	const body = await response.text();
	let data: unknown;
	if (body) {
		try {
			data = JSON.parse(body);
		} catch (error) {
			if (response.ok || !(error instanceof SyntaxError)) throw error;
			data = body;
		}
	}
	return { data, status: response.status, headers: response.headers } as T;
}

export function dataForStatus<
	Response extends { status: number; data: unknown },
	Status extends Response["status"],
>(
	response: Response,
	...statuses: Status[]
): Extract<Response, { status: Status }>["data"] | undefined {
	if (
		response.data == null ||
		!statuses.some((status) => response.status === status)
	)
		return undefined;
	return response.data as Extract<Response, { status: Status }>["data"];
}
