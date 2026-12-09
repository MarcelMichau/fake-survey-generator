import type { components } from "../api/generated";

export type UserModel = components["schemas"]["UserResponse"];
export type SurveyResponse = components["schemas"]["SurveyResponse"];
export type SurveyModel = SurveyResponse & { eTag: string };
export type UserSurveyModel = components["schemas"]["UserSurveyResponse"];
export type SurveyOptionModel = components["schemas"]["SurveyOptionResponse"];
export type CreateSurveyCommand = components["schemas"]["CreateSurveyRequest"];
export type AnalyzeSurveyCommand =
	components["schemas"]["AnalyzeSurveyRequest"];
export type SurveyAnalysisWarningModel =
	components["schemas"]["SurveyAnalysisWarningModel"];
export type SurveyAnalysisModel = components["schemas"]["SurveyAnalysisModel"];
export type SurveyOptionDto = components["schemas"]["SurveyOptionRequest"];
