import {
	type AccountInfo,
	InteractionRequiredAuthError,
	type IPublicClientApplication,
} from "@azure/msal-browser";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render } from "vitest-browser-react";

vi.unmock("./identity");

const { IdentityProvider, useIdentity } =
	await vi.importActual<typeof import("./identity")>("./identity");

const msal = {
	clientId: "ui-client",
	authority: "https://login.microsoftonline.com/tenant",
	scopes: ["api://fsg/Surveys.Read", "api://fsg/Surveys.Write"],
};

const account = {
	homeAccountId: "home",
	environment: "login.microsoftonline.com",
	tenantId: "tenant",
	username: "ada@example.test",
	localAccountId: "local-id",
	name: "Ada",
	idTokenClaims: { oid: "object-id", email: "ada@contoso.test" },
} as AccountInfo;

function fakeClient(signedIn: AccountInfo | null) {
	return {
		handleRedirectPromise: vi.fn(async () => null),
		getAllAccounts: vi.fn(() => (signedIn ? [signedIn] : [])),
		setActiveAccount: vi.fn(),
		acquireTokenSilent: vi.fn(async () => ({ accessToken: "delegated-token" })),
		acquireTokenRedirect: vi.fn(async () => {}),
		loginRedirect: vi.fn(async () => {}),
		logoutRedirect: vi.fn(async () => {}),
	};
}

function Probe() {
	const identity = useIdentity();
	const [token, setToken] = useState("");
	return (
		<div>
			<p data-testid="state">
				{identity.isLoading
					? "loading"
					: identity.isAuthenticated
						? `signed in ${identity.user?.sub} ${identity.user?.name} ${identity.user?.email}`
						: "signed out"}
			</p>
			<p data-testid="token">{token}</p>
			<button type="button" onClick={identity.loginWithRedirect}>
				Sign in
			</button>
			<button type="button" onClick={identity.logout}>
				Sign out
			</button>
			<button
				type="button"
				onClick={() =>
					identity
						.getAccessTokenSilently()
						.then(setToken, (error: Error) => setToken(`failed: ${error.name}`))
				}
			>
				Get token
			</button>
		</div>
	);
}

describe("IdentityProvider", () => {
	let client: ReturnType<typeof fakeClient>;

	beforeEach(() => {
		sessionStorage.clear();
		client = fakeClient(account);
	});

	async function renderWith(identityMode: "msal" | "devToken") {
		const createClient = vi.fn(
			async () => client as unknown as IPublicClientApplication,
		);
		const screen = await render(
			<IdentityProvider
				loadConfig={async () =>
					identityMode === "msal"
						? { identityMode, msal }
						: { identityMode, msal: null }
				}
				createClient={createClient}
			>
				<Probe />
			</IdentityProvider>,
		);
		return { screen, createClient };
	}

	it("stays loading until the client configuration arrives", async () => {
		const screen = await render(
			<IdentityProvider loadConfig={() => new Promise(() => {})}>
				<Probe />
			</IdentityProvider>,
		);

		await expect
			.element(screen.getByTestId("state"))
			.toHaveTextContent("loading");
	});

	it("uses development tokens when the API reports devToken mode", async () => {
		const { screen, createClient } = await renderWith("devToken");

		await expect
			.element(screen.getByTestId("state"))
			.toHaveTextContent("signed out");
		expect(createClient).not.toHaveBeenCalled();
	});

	it("signs in with MSAL using the API's client configuration", async () => {
		const { screen, createClient } = await renderWith("msal");

		await expect
			.element(screen.getByTestId("state"))
			.toHaveTextContent("signed in object-id Ada ada@contoso.test");
		expect(createClient).toHaveBeenCalledWith(msal);
		expect(client.setActiveAccount).toHaveBeenCalledWith(account);

		await screen.getByRole("button", { name: "Get token" }).click();

		await expect
			.element(screen.getByTestId("token"))
			.toHaveTextContent("delegated-token");
		expect(client.acquireTokenSilent).toHaveBeenCalledWith({
			scopes: msal.scopes,
			account,
		});
	});

	it("redirects for consent when a silent token needs interaction", async () => {
		client.acquireTokenSilent.mockRejectedValue(
			new InteractionRequiredAuthError("consent_required", "test-correlation"),
		);
		const { screen } = await renderWith("msal");
		await expect
			.element(screen.getByTestId("state"))
			.toHaveTextContent("signed in object-id Ada ada@contoso.test");

		await screen.getByRole("button", { name: "Get token" }).click();

		await expect
			.element(screen.getByTestId("token"))
			.toHaveTextContent("failed: InteractionRequiredAuthError");
		expect(client.acquireTokenRedirect).toHaveBeenCalledWith({
			scopes: msal.scopes,
			account,
		});
	});

	it("starts sign-in and sign-out as redirects", async () => {
		client = fakeClient(null);
		const { screen } = await renderWith("msal");
		await expect
			.element(screen.getByTestId("state"))
			.toHaveTextContent("signed out");

		await screen.getByRole("button", { name: "Sign in" }).click();
		await screen.getByRole("button", { name: "Sign out" }).click();

		expect(client.loginRedirect).toHaveBeenCalledWith({ scopes: msal.scopes });
		expect(client.logoutRedirect).toHaveBeenCalledWith({ account: undefined });
	});
});
