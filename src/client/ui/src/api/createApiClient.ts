import {
	analyzeSurvey,
	createSurvey,
	deleteSurvey,
	getSurvey,
	getUserSurveys,
	register,
} from "./generated";

export function createApiClient(send = (request: Request) => fetch(request)) {
	const transport: typeof fetch = (input, init) =>
		send(new Request(input, init));
	return {
		analyzeSurvey: (
			body: Parameters<typeof analyzeSurvey>[0],
			init?: RequestInit,
		) => analyzeSurvey(body, { ...init, transport }),
		createSurvey: (
			body: Parameters<typeof createSurvey>[0],
			init?: RequestInit,
		) => createSurvey(body, { ...init, transport }),
		deleteSurvey: (id: number, init?: RequestInit) =>
			deleteSurvey(id, { ...init, transport }),
		getSurvey: (id: number, init?: RequestInit) =>
			getSurvey(id, { ...init, transport }),
		getUserSurveys: (init?: RequestInit) =>
			getUserSurveys({ ...init, transport }),
		register: (init?: RequestInit) => register({ ...init, transport }),
	};
}
