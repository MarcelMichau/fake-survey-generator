import { useAuth0 } from "@auth0/auth0-react";
import { useMemo } from "react";
import { getFakeSurveyGeneratorAPI } from "../api/generated";

export function useApiClient() {
	const { getAccessTokenSilently } = useAuth0();
	return useMemo(
		() =>
			getFakeSurveyGeneratorAPI(async (input, init) => {
				const request = new Request(input, init);
				request.signal.throwIfAborted();
				const token = await getAccessTokenSilently();
				request.signal.throwIfAborted();
				request.headers.set("Authorization", `Bearer ${token}`);
				return fetch(request);
			}),
		[getAccessTokenSilently],
	);
}
