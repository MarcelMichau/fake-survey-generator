import { useIdentity } from "../auth/identity";
import { QueryClientProvider } from "@tanstack/react-query";
import { type ReactElement, useEffect } from "react";
import { render as browserRender } from "vitest-browser-react";
import "../index.css";
import { createQueryClient } from "../api/ApiQueryProvider";
import { registrationKey, SurveySession } from "../api/SurveySession";

export function render(ui: ReactElement) {
	const client = createQueryClient();
	const cancellation = new AbortController();
	return browserRender(ui, {
		wrapper: ({ children }) => {
			useEffect(
				() => () => {
					cancellation.abort();
					client.clear();
				},
				[],
			);
			const { isAuthenticated, user } = useIdentity();
			const userId = isAuthenticated ? user?.sub : undefined;
			if (userId && !client.getQueryState(registrationKey(userId))) {
				client.setQueryData(registrationKey(userId), { id: 1 });
			}
			return (
				<QueryClientProvider client={client}>
					<SurveySession userId={userId} signal={cancellation.signal}>
						{children}
					</SurveySession>
				</QueryClientProvider>
			);
		},
	});
}
