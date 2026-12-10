import {
	type AccountInfo,
	createStandardPublicClientApplication,
	InteractionRequiredAuthError,
	type IPublicClientApplication,
} from "@azure/msal-browser";
import {
	createContext,
	type ReactNode,
	useCallback,
	useContext,
	useEffect,
	useMemo,
	useState,
} from "react";
export type MsalConfig = {
	clientId: string;
	authority: string;
	scopes: string[];
};

export type ClientConfig =
	| { identityMode: "devToken"; msal: null }
	| { identityMode: "msal"; msal: MsalConfig };

export type IdentityUser = { sub: string; name?: string; email?: string };

export type Identity = {
	isAuthenticated: boolean;
	isLoading: boolean;
	user: IdentityUser | undefined;
	getAccessTokenSilently: () => Promise<string>;
	loginWithRedirect: () => void;
	logout: () => void;
};

export const devTokenStorageKey = "fsg.dev-token";

type TokenClaims = {
	oid?: string;
	sub?: string;
	name?: string;
	email?: string;
	exp?: number;
};

export function readClaims(token: string): TokenClaims | null {
	const payload = token.split(".")[1];
	if (!payload) return null;
	try {
		const json = atob(payload.replaceAll("-", "+").replaceAll("_", "/"));
		return JSON.parse(
			new TextDecoder().decode(Uint8Array.from(json, (c) => c.charCodeAt(0))),
		) as TokenClaims;
	} catch {
		return null;
	}
}

function storedToken(): string | null {
	try {
		const token = sessionStorage.getItem(devTokenStorageKey);
		const claims = token ? readClaims(token) : null;
		if (!token || !claims) return null;
		if (claims.exp && claims.exp * 1000 <= Date.now()) return null;
		return token;
	} catch {
		return null;
	}
}

const IdentityContext = createContext<Identity | null>(null);

export function DevTokenIdentityProvider({
	children,
}: {
	children: ReactNode;
}) {
	const [token, setToken] = useState(storedToken);
	const claims = token ? readClaims(token) : null;
	const subject = claims?.oid ?? claims?.sub;

	const loginWithRedirect = useCallback(() => {
		const pasted = window
			.prompt(
				"Paste a development token from: dotnet scripts/dev-token.cs -- --scope Surveys.Read --scope Surveys.Write --name <name> --email <email>",
			)
			?.trim();
		if (!pasted || !readClaims(pasted)) return;
		try {
			sessionStorage.setItem(devTokenStorageKey, pasted);
		} catch {}
		setToken(pasted);
	}, []);

	const logout = useCallback(() => {
		try {
			sessionStorage.removeItem(devTokenStorageKey);
		} catch {}
		setToken(null);
	}, []);

	const getAccessTokenSilently = useCallback(async () => {
		if (!token) throw new Error("Sign in to call the API.");
		return token;
	}, [token]);

	const identity = useMemo<Identity>(
		() => ({
			isAuthenticated: !!subject,
			isLoading: false,
			user: subject
				? { sub: subject, name: claims?.name, email: claims?.email }
				: undefined,
			getAccessTokenSilently,
			loginWithRedirect,
			logout,
		}),
		[
			subject,
			claims?.name,
			claims?.email,
			getAccessTokenSilently,
			loginWithRedirect,
			logout,
		],
	);

	return (
		<IdentityContext.Provider value={identity}>
			{children}
		</IdentityContext.Provider>
	);
}

const loadingIdentity: Identity = {
	isAuthenticated: false,
	isLoading: true,
	user: undefined,
	getAccessTokenSilently: () =>
		Promise.reject(new Error("Sign-in is still starting.")),
	loginWithRedirect: () => {},
	logout: () => {},
};

export type MsalClientFactory = (
	config: MsalConfig,
) => Promise<IPublicClientApplication>;

export const createMsalClient: MsalClientFactory = (config) =>
	createStandardPublicClientApplication({
		auth: {
			clientId: config.clientId,
			authority: config.authority,
			redirectUri: `${window.location.origin}/`,
			postLogoutRedirectUri: `${window.location.origin}/`,
		},
		cache: { cacheLocation: "sessionStorage" },
	});

function userFor(account: AccountInfo): IdentityUser {
	const claims = account.idTokenClaims as TokenClaims | undefined;
	return {
		sub: claims?.oid ?? account.localAccountId,
		name: account.name ?? claims?.name,
		email: claims?.email ?? account.username,
	};
}

export function MsalIdentityProvider({
	config,
	createClient = createMsalClient,
	children,
}: {
	config: MsalConfig;
	createClient?: MsalClientFactory;
	children: ReactNode;
}) {
	const [client, setClient] = useState<IPublicClientApplication | null>(null);
	const [account, setAccount] = useState<AccountInfo | null>(null);
	const [failure, setFailure] = useState<Error | null>(null);

	useEffect(() => {
		let active = true;
		(async () => {
			const created = await createClient(config);
			const redirect = await created.handleRedirectPromise();
			const signedIn = redirect?.account ?? created.getAllAccounts()[0] ?? null;
			created.setActiveAccount(signedIn);
			if (!active) return;
			setClient(created);
			setAccount(signedIn);
		})().catch((error: unknown) => {
			if (active)
				setFailure(error instanceof Error ? error : new Error(String(error)));
		});
		return () => {
			active = false;
		};
	}, [config, createClient]);

	const scopes = config.scopes;

	const getAccessTokenSilently = useCallback(async () => {
		if (!client || !account) throw new Error("Sign in to call the API.");
		try {
			return (await client.acquireTokenSilent({ scopes, account })).accessToken;
		} catch (error) {
			if (error instanceof InteractionRequiredAuthError) {
				await client.acquireTokenRedirect({ scopes, account });
			}
			throw error;
		}
	}, [client, account, scopes]);

	const loginWithRedirect = useCallback(() => {
		void client?.loginRedirect({ scopes });
	}, [client, scopes]);

	const logout = useCallback(() => {
		void client?.logoutRedirect({ account: account ?? undefined });
	}, [client, account]);

	const identity = useMemo<Identity>(
		() =>
			client
				? {
						isAuthenticated: !!account,
						isLoading: false,
						user: account ? userFor(account) : undefined,
						getAccessTokenSilently,
						loginWithRedirect,
						logout,
					}
				: loadingIdentity,
		[client, account, getAccessTokenSilently, loginWithRedirect, logout],
	);

	if (failure) throw failure;

	return (
		<IdentityContext.Provider value={identity}>
			{children}
		</IdentityContext.Provider>
	);
}

export type ClientConfigLoader = () => Promise<ClientConfig>;

export const loadClientConfig: ClientConfigLoader = async () => {
	const response = await fetch("/client-config.json");
	if (!response.ok)
		throw new Error(`Client configuration failed (${response.status}).`);
	return (await response.json()) as ClientConfig;
};

export function IdentityProvider({
	loadConfig = loadClientConfig,
	createClient,
	children,
}: {
	loadConfig?: ClientConfigLoader;
	createClient?: MsalClientFactory;
	children: ReactNode;
}) {
	const [config, setConfig] = useState<ClientConfig | null>(null);
	const [failure, setFailure] = useState<Error | null>(null);

	useEffect(() => {
		let active = true;
		loadConfig().then(
			(loaded) => {
				if (active) setConfig(loaded);
			},
			(error: unknown) => {
				if (active)
					setFailure(error instanceof Error ? error : new Error(String(error)));
			},
		);
		return () => {
			active = false;
		};
	}, [loadConfig]);

	if (failure) throw failure;

	if (!config)
		return (
			<IdentityContext.Provider value={loadingIdentity}>
				{children}
			</IdentityContext.Provider>
		);

	if (config.identityMode === "msal")
		return (
			<MsalIdentityProvider config={config.msal} createClient={createClient}>
				{children}
			</MsalIdentityProvider>
		);

	return <DevTokenIdentityProvider>{children}</DevTokenIdentityProvider>;
}

export function useIdentity(): Identity {
	const identity = useContext(IdentityContext);
	if (!identity) throw new Error("useIdentity requires an identity provider.");
	return identity;
}
