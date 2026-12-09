import {
	createContext,
	type ReactNode,
	useCallback,
	useContext,
	useMemo,
	useState,
} from "react";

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

export function useIdentity(): Identity {
	const identity = useContext(IdentityContext);
	if (!identity) throw new Error("useIdentity requires an identity provider.");
	return identity;
}
