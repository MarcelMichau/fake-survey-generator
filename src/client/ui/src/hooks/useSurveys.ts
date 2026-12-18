import { useQueryClient } from "@tanstack/react-query";
import { ApiError, validationFields } from "../api/ApiError";
import { dataForStatus } from "../api/fetchApi";
import {
	analyzeSurvey,
	createSurvey,
	deleteSurvey,
	getUserSurveys,
} from "../api/generated";
import {
	useRegisteredSurveyMutation,
	useRegisteredSurveyQuery,
	useSurveySession,
} from "../api/SurveySession";
import type {
	AnalyzeSurveyCommand,
	CreateSurveyCommand,
	UserSurveyModel,
} from "../types";
import { useApiClient } from "./useApiClient";

export const surveyKeys = {
	all: ["surveys"] as const,
	list: (userId: string | undefined) => ["surveys", userId, "list"] as const,
	detail: (userId: string | undefined, id: number | null) =>
		["surveys", userId, "detail", id] as const,
};

export function useUserSurveys(enabled: boolean) {
	const client = useApiClient();
	const { userId } = useSurveySession();
	return useRegisteredSurveyQuery({
		queryKey: surveyKeys.list(userId),
		enabled,
		queryFn: async ({ signal }) => {
			const response = await client(getUserSurveys, { signal });
			const data = dataForStatus(response, 200);
			if (data !== undefined) return data;
			throw new ApiError("Failed to fetch surveys", response.status);
		},
	});
}

export function useCreateSurvey() {
	const client = useApiClient();
	const cache = useQueryClient();
	const session = useSurveySession();
	return useRegisteredSurveyMutation({
		mutationFn: async (body: CreateSurveyCommand) => {
			const response = await client(
				createSurvey,
				{ signal: session.signal },
				body,
			);
			const data = dataForStatus(response, 201);
			if (data !== undefined) return data;
			throw new ApiError(
				"Please try again or create an issue on GitHub",
				response.status,
				response.status === 422 ? validationFields(response.data) : [],
			);
		},
		onCacheSync: async (survey) => {
			const key = surveyKeys.detail(session.userId, survey.id);
			await cache.cancelQueries({ queryKey: key });
			session.requireReady();
			cache.setQueryData(key, survey);
			await cache.invalidateQueries({
				queryKey: surveyKeys.list(session.userId),
			});
		},
	});
}

export function useAnalyzeSurvey() {
	const client = useApiClient();
	const session = useSurveySession();
	return useRegisteredSurveyMutation({
		mutationFn: async (body: AnalyzeSurveyCommand) => {
			const response = await client(
				analyzeSurvey,
				{ signal: session.signal },
				body,
			);
			const data = dataForStatus(response, 200);
			if (data !== undefined) return data;
			throw new ApiError(
				"Survey analysis is temporarily unavailable. Please try again.",
				response.status,
				response.status === 422 ? validationFields(response.data) : [],
			);
		},
	});
}

export function useDeleteSurvey() {
	const client = useApiClient();
	const cache = useQueryClient();
	const session = useSurveySession();
	return useRegisteredSurveyMutation({
		mutationFn: async (id: number) => {
			const { status } = await client(
				deleteSurvey,
				{ signal: session.signal },
				id,
			);
			if (status < 200 || status >= 300)
				throw new ApiError("Failed to delete survey", status);
			return id;
		},
		onCacheSync: async (id) => {
			await Promise.all([
				cache.cancelQueries({
					queryKey: surveyKeys.detail(session.userId, id),
				}),
				cache.cancelQueries({ queryKey: surveyKeys.list(session.userId) }),
			]);
			session.requireReady();
			cache.setQueryData(surveyKeys.detail(session.userId, id), null);
			cache.setQueryData<UserSurveyModel[]>(
				surveyKeys.list(session.userId),
				(surveys) => surveys?.filter((survey) => survey.id !== id),
			);
			await cache.invalidateQueries({
				queryKey: surveyKeys.list(session.userId),
			});
		},
	});
}
