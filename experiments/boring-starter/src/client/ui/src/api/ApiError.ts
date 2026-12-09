export type FieldErrors = Record<string, string[]>;

export class ApiError extends Error {
	readonly status: number;
	readonly validationErrors: string[];
	readonly fieldErrors: FieldErrors;
	readonly code: string | undefined;
	constructor(
		message: string,
		status: number,
		validationErrors: string[] | FieldErrors = [],
		code?: string,
	) {
		super(message);
		this.status = status;
		this.code = code;
		this.fieldErrors = Array.isArray(validationErrors) ? {} : validationErrors;
		this.validationErrors = Array.isArray(validationErrors)
			? validationErrors
			: Object.values(validationErrors).flat();
	}
}

const fieldNames: Record<string, string> = {
	surveytopic: "SurveyTopic",
	respondenttype: "RespondentType",
	numberofrespondents: "NumberOfRespondents",
	surveyoptions: "SurveyOptions",
};

function fieldName(key: string): string {
	const option = /^surveyoptions\[(\d+)\]\.(\w+)$/i.exec(key);
	if (option) {
		const property =
			option[2].toLowerCase() === "optiontext"
				? "OptionText"
				: "PreferredNumberOfVotes";
		return `SurveyOptions[${option[1]}].${property}`;
	}
	return fieldNames[key.toLowerCase()] ?? key;
}

export function validationFields(error: unknown): FieldErrors {
	if (!error || typeof error !== "object") return {};
	const source =
		"errors" in error && error.errors && typeof error.errors === "object"
			? error.errors
			: error;
	return Object.fromEntries(
		Object.entries(source).flatMap(([field, value]) => {
			const messages = Array.isArray(value)
				? value.filter((item): item is string => typeof item === "string")
				: [];
			return messages.length ? [[fieldName(field), messages]] : [];
		}),
	);
}

type Problem = { detail?: unknown; code?: unknown };

export function problemError(
	fallback: string,
	response: Response,
	error: unknown,
): ApiError {
	const problem = (error && typeof error === "object" ? error : {}) as Problem;
	const code = typeof problem.code === "string" ? problem.code : undefined;
	if (response.status === 400) {
		return new ApiError(fallback, 400, validationFields(error), code);
	}
	if (response.status === 422 && typeof problem.detail === "string") {
		return new ApiError(problem.detail, 422, [], code);
	}
	return new ApiError(fallback, response.status, [], code);
}
