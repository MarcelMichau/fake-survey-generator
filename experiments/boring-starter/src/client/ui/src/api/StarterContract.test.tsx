import { useQueryClient } from "@tanstack/react-query";
import createClient from "openapi-fetch";
import { act, StrictMode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { useApiClient } from "../hooks/useApiClient";
import { useSurveyDraft } from "../hooks/useSurveyDraft";
import { useSurveyFetch } from "../hooks/useSurveyFetch";
import { useDeleteSurvey } from "../hooks/useSurveys";
import { render } from "../test/test-utils";
import { ApiError, problemError, validationFields } from "./ApiError";
import type { paths } from "./generated";

vi.mock("../hooks/useApiClient");

type Sent = { method: string; path: string; headers: Headers };

const created = {
	id: 7,
	topic: "Tabs or spaces?",
	respondentType: "Developers",
	numberOfRespondents: 10,
	isRigged: false,
	createdOn: "2026-12-09T00:00:00Z",
	options: [],
};

function json(
	data: unknown,
	status: number,
	headers: Record<string, string> = {},
) {
	return new Response(JSON.stringify(data), {
		status,
		headers: { "Content-Type": "application/json", ...headers },
	});
}

describe("Starter API contract in the UI", () => {
	const sent: Sent[] = [];
	const respond = vi.fn<(request: Request) => Promise<Response>>();

	beforeEach(() => {
		sent.length = 0;
		respond.mockReset();
		vi.mocked(useApiClient).mockReturnValue(
			createClient<paths>({
				baseUrl: window.location.origin,
				fetch: async (request: Request) => {
					sent.push({
						method: request.method,
						path: new URL(request.url).pathname,
						headers: request.headers,
					});
					return respond(request);
				},
			}),
		);
	});

	async function renderDraft() {
		let draft: ReturnType<typeof useSurveyDraft> | undefined;
		function Probe() {
			useQueryClient();
			draft = useSurveyDraft({ loading: false, onSurveyCreated: () => {} });
			return null;
		}
		await render(
			<StrictMode>
				<Probe />
			</StrictMode>,
		);
		return () => {
			if (!draft) throw new Error("Draft did not render");
			return draft;
		};
	}

	function fill(draft: ReturnType<typeof useSurveyDraft>) {
		draft.updateSurveyField("topic", "Tabs or spaces?");
		draft.updateSurveyField("respondentType", "Developers");
		draft.updateSurveyField("numberOfRespondents", 10);
		draft.updateOption(1, { optionText: "Tabs" });
	}

	it("retries a failed creation with the same idempotency key and rotates it after success", async () => {
		respond
			.mockResolvedValueOnce(new Response(null, { status: 503 }))
			.mockResolvedValueOnce(json(created, 201, { ETag: '"v1"' }))
			.mockResolvedValueOnce(
				json({ ...created, id: 8 }, 201, { ETag: '"v2"' }),
			);
		const draft = await renderDraft();

		await act(async () => {
			fill(draft());
			await draft().create();
		});
		await act(async () => draft().create());
		await act(async () => draft().create());

		const keys = sent.map((request) => request.headers.get("Idempotency-Key"));
		expect(sent.map((request) => `${request.method} ${request.path}`)).toEqual([
			"POST /v1/surveys",
			"POST /v1/surveys",
			"POST /v1/surveys",
		]);
		expect(keys[0]).toBeTruthy();
		expect(keys[1]).toBe(keys[0]);
		expect(keys[2]).not.toBe(keys[1]);
	});

	it("uses a new idempotency key after the draft is edited", async () => {
		respond.mockResolvedValue(new Response(null, { status: 503 }));
		const draft = await renderDraft();

		await act(async () => {
			fill(draft());
			await draft().create();
		});
		await act(async () => {
			draft().updateSurveyField("topic", "Tea or coffee?");
			await draft().create();
		});

		expect(sent[1].headers.get("Idempotency-Key")).not.toBe(
			sent[0].headers.get("Idempotency-Key"),
		);
	});

	it("keeps the detail ETag and deletes with it as If-Match", async () => {
		respond
			.mockResolvedValueOnce(json(created, 200, { ETag: '"detail-etag"' }))
			.mockResolvedValueOnce(new Response(null, { status: 204 }));
		let detail: ReturnType<typeof useSurveyFetch> | undefined;
		let deletion: ReturnType<typeof useDeleteSurvey> | undefined;
		function Probe() {
			detail = useSurveyFetch(7);
			deletion = useDeleteSurvey();
			return <span>{detail.survey?.eTag ?? "loading"}</span>;
		}
		const screen = await render(<Probe />);
		await expect.element(screen.getByText('"detail-etag"')).toBeInTheDocument();

		const survey = detail?.survey;
		if (!survey || !deletion) throw new Error("Detail did not load");
		await act(async () => {
			await deletion?.mutateAsync({ id: survey.id, eTag: survey.eTag });
		});

		expect(sent[1].method).toBe("DELETE");
		expect(sent[1].path).toBe("/v1/surveys/7");
		expect(sent[1].headers.get("If-Match")).toBe('"detail-etag"');
	});

	it("explains a stale delete (412)", async () => {
		respond.mockResolvedValue(
			json({ code: "survey.precondition-failed" }, 412),
		);
		let deletion: ReturnType<typeof useDeleteSurvey> | undefined;
		function Probe() {
			deletion = useDeleteSurvey();
			return null;
		}
		await render(<Probe />);

		await act(async () => {
			await expect(
				deletion?.mutateAsync({ id: 7, eTag: '"stale"' }),
			).rejects.toThrow("changed since you loaded it");
		});
	});

	it("maps starter validation problems onto the form's field names", () => {
		expect(
			validationFields({
				errors: {
					surveyTopic: ["Topic is required"],
					"SurveyOptions[1].OptionText": ["Too long"],
					"surveyOptions[0].preferredNumberOfVotes": ["Bad"],
					NumberOfRespondents: ["Out of range"],
				},
			}),
		).toEqual({
			SurveyTopic: ["Topic is required"],
			"SurveyOptions[1].OptionText": ["Too long"],
			"SurveyOptions[0].PreferredNumberOfVotes": ["Bad"],
			NumberOfRespondents: ["Out of range"],
		});
	});

	it("shows a broken domain rule's detail as the form error", () => {
		const error = problemError(
			"fallback",
			new Response(null, { status: 422 }),
			{ detail: "Duplicate survey option.", code: "surveys.duplicate-option" },
		);

		expect(error).toBeInstanceOf(ApiError);
		expect(error.message).toBe("Duplicate survey option.");
		expect(error.code).toBe("surveys.duplicate-option");
		expect(error.validationErrors).toEqual([]);
	});
});
