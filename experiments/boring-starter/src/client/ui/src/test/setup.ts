import "vitest-browser-react";
import type { ReactNode } from "react";
import { vi } from "vitest";

vi.mock("../auth/identity", () => ({
	useIdentity: vi.fn(() => ({
		isAuthenticated: true,
		isLoading: false,
		user: { sub: "test-user-id", name: "Test User" },
		getAccessTokenSilently: vi.fn(async () => "test-token"),
		loginWithRedirect: vi.fn(),
		logout: vi.fn(),
	})),
	DevTokenIdentityProvider: ({ children }: { children: ReactNode }) => children,
}));
