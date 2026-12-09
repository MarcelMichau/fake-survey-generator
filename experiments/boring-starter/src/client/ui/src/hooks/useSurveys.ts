import { useQueryClient } from "@tanstack/react-query";
import { ApiError, problemError } from "../api/ApiError";
import { idempotencyHeader, newIdempotencyKey } from "../api/idempotency";
import {
	useRegisteredSurveyMutation,
	useRegisteredSurveyQuery,
	useSurveySession,
} from "../api/SurveySession";
import type {
	AnalyzeSurveyCommand,
	CreateSurveyCommand,
	SurveyModel,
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
			const { data, response } = await client.GET("/v1/surveys", { signal });
			if (!response.ok || !data)
				throw new ApiError("Failed to fetch surveys", response.status);
			return data;
		},
	});
}

export type CreateSurveyVariables = {
	command: CreateSurveyCommand;
	idempotencyKey: string;
};

export function useCreateSurvey() {
	const client = useApiClient();
	const cache = useQueryClient();
	const session = useSurveySession();
	return useRegisteredSurveyMutation({
		mutationFn: async ({
			command,
			idempotencyKey,
		}: CreateSurveyVariables): Promise<SurveyModel> => {
			const { data, error, response } = await client.POST("/v1/surveys", {
				body: command,
				params: { header: { [idempotencyHeader]: idempotencyKey } },
				signal: session.signal,
			});
			if (response.status !== 201 || !data) {
				throw problemError(
					"Please try again or create an issue on GitHub",
					response,
					error,
				);
			}
			return { ...data, eTag: response.headers.get("ETag") ?? "" };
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
			const { data, error, response } = await client.POST(
				"/v1/surveys/analysis",
				{
					body,
					params: { header: { [idempotencyHeader]: newIdempotencyKey() } },
					signal: session.signal,
				},
			);
			if (!response.ok || !data) {
				throw problemError(
					"Survey analysis is temporarily unavailable. Please try again.",
					response,
					error,
				);
			}
			return data;
		},
	});
}

export type DeleteSurveyVariables = { id: number; eTag: string };

export function useDeleteSurvey() {
	const client = useApiClient();
	const cache = useQueryClient();
	const session = useSurveySession();
	return useRegisteredSurveyMutation({
		mutationFn: async ({ id, eTag }: DeleteSurveyVariables) => {
			const { response } = await client.DELETE("/v1/surveys/{id}", {
				params: { path: { id }, header: { "If-Match": eTag } },
				signal: session.signal,
			});
			if (response.status === 412)
				throw new ApiError(
					"This survey changed since you loaded it. Refresh and try again.",
					response.status,
				);
			if (!response.ok)
				throw new ApiError("Failed to delete survey", response.status);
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
