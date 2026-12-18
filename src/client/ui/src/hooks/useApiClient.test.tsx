import { useAuth0 } from "@auth0/auth0-react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { render } from "vitest-browser-react";
import { deleteSurvey, getSurvey } from "../api/generated";
import { useApiClient } from "./useApiClient";

type ApiClient = ReturnType<typeof useApiClient>;

function Probe({ onClient }: { onClient: (client: ApiClient) => void }) {
	onClient(useApiClient());
	return null;
}

async function renderClient() {
	let client: ApiClient | undefined;
	await render(
		<Probe
			onClient={(value) => {
				client = value;
			}}
		/>,
	);
	if (!client) throw new Error("API client did not render");
	return client;
}

describe("Authenticated API client", () => {
	afterEach(() => {
		vi.restoreAllMocks();
	});

	it("adds the Auth0 token to the generated request", async () => {
		const fetch = vi
			.spyOn(globalThis, "fetch")
			.mockResolvedValue(new Response(null, { status: 204 }));
		const client = await renderClient();

		await client(deleteSurvey, {}, 42);

		expect(fetch).toHaveBeenCalledOnce();
		const request = fetch.mock.calls[0][0] as Request;
		expect(request.url).toBe(new URL("/api/survey/42", location.origin).href);
		expect(request.method).toBe("DELETE");
		expect(request.headers.get("Authorization")).toBe("Bearer test-token");
	});

	it("does not send a request cancelled while Auth0 is acquiring its token", async () => {
		let resolveToken!: (token: string) => void;
		const promise = new Promise<string>((resolve) => {
			resolveToken = resolve;
		});
		const auth = useAuth0();
		const getAccessTokenSilently = vi
			.spyOn(auth, "getAccessTokenSilently")
			.mockReturnValue(promise);
		vi.mocked(useAuth0).mockReturnValueOnce(auth);
		const fetch = vi.spyOn(globalThis, "fetch");
		const client = await renderClient();
		const controller = new AbortController();

		const result = client(getSurvey, { signal: controller.signal }, 42);
		expect(getAccessTokenSilently).toHaveBeenCalledOnce();
		controller.abort();
		resolveToken("test-token");

		await expect(result).rejects.toMatchObject({ name: "AbortError" });
		expect(fetch).not.toHaveBeenCalled();
	});
});
