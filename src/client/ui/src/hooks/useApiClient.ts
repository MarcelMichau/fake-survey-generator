import { useAuth0 } from "@auth0/auth0-react";
import { useMemo } from "react";
import { createApiClient } from "../api/createApiClient";

export function useApiClient() {
	const { getAccessTokenSilently } = useAuth0();
	return useMemo(
		() =>
			createApiClient(async (request) => {
				request.signal.throwIfAborted();
				const token = await getAccessTokenSilently();
				request.signal.throwIfAborted();
				request.headers.set("Authorization", `Bearer ${token}`);
				return fetch(request);
			}),
		[getAccessTokenSilently],
	);
}
