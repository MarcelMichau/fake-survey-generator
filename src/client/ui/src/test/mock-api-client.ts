import { createApiClient } from "../api/createApiClient";

export { createApiClient as testApiClient };

type MockResponse = {
	status?: number;
	ok?: boolean;
	json?: () => Promise<unknown>;
};

export function mockApiClient(
	apiCall: (url: string, options?: RequestInit) => Promise<MockResponse>,
) {
	return createApiClient(async (request) => {
		const url = new URL(request.url).pathname.slice(1);
		const body = await request.text();
		const result =
			request.method === "GET"
				? await apiCall(url)
				: await apiCall(url, {
						method: request.method,
						...(body ? { body } : {}),
					});
		const status = result.status ?? (result.ok === false ? 500 : 200);
		return new Response(
			status === 204 ? null : JSON.stringify(await result.json?.()),
			{
				status,
				headers: { "Content-Type": "application/json" },
			},
		);
	});
}
