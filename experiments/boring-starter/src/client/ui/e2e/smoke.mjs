import assert from "node:assert/strict";
import { chromium } from "playwright";

const base = process.env.SMOKE_BASE_URL;
const owner = process.env.SMOKE_TOKEN;
const other = process.env.SMOKE_OTHER_TOKEN;
const question = "Which editor should the team use?";
const draft = {
	surveyTopic: question,
	respondentType: "Developers",
	surveyOptions: [
		{ optionText: "Vim", preferredNumberOfVotes: 20 },
		{ optionText: "Emacs" },
	],
};
const api = (path, { method = "GET", bearer = owner, body, headers = {} } = {}) =>
	fetch(new URL(`/v1/surveys${path}`, base), {
		method,
		headers: {
			Authorization: `Bearer ${bearer}`,
			...(method === "POST" && { "Idempotency-Key": crypto.randomUUID() }),
			...(body && { "Content-Type": "application/json" }),
			...headers,
		},
		body: body && JSON.stringify(body),
	});
const step = (name) => console.log(`smoke: ${name}`);

const readOnly = await api("/analysis", {
	method: "POST",
	bearer: process.env.SMOKE_READ_ONLY_TOKEN,
	body: draft,
});
assert.equal(readOnly.status, 403);
const tooMany = await api("/analysis", {
	method: "POST",
	body: { ...draft, surveyOptions: Array.from({ length: 21 }, (_, i) => ({ optionText: `Option ${i}` })) },
});
assert.equal(tooMany.status, 400);
const unavailable = await api("/analysis", {
	method: "POST",
	body: { ...draft, surveyTopic: "Provider unavailable" },
});
assert.equal(unavailable.status, 503);
assert.equal((await unavailable.json()).code, "survey-analysis.request.failed");
step("analysis endpoint rejects read-only tokens, 21 options and maps provider failures to 503");

const browser = await chromium.launch();
try {
	const signedIn = async (token) => {
		const context = await browser.newContext();
		await context.addInitScript((value) => sessionStorage.setItem("fsg.dev-token", value), token);
		const page = await context.newPage();
		page.setDefaultTimeout(15_000);
		return { context, page };
	};

	const { context, page } = await signedIn(owner);
	const sent = [];
	page.on("request", (request) => {
		const { pathname } = new URL(request.url());
		if (pathname.startsWith("/v1/")) sent.push({ method: request.method(), pathname, headers: request.headers() });
	});
	let dropFirstCreate = true;
	await page.route("**/v1/surveys", async (route) => {
		if (route.request().method() !== "POST" || !dropFirstCreate) return route.continue();
		dropFirstCreate = false;
		const accepted = await route.fetch();
		assert.equal(accepted.status(), 201);
		await route.abort("connectionreset");
	});

	const registration = page.waitForResponse((response) => new URL(response.url()).pathname === "/v1/surveys/registration");
	await page.goto(base);
	assert.equal((await registration).status(), 201);
	await page.getByRole("heading", { name: "Survey workspace" }).waitFor();
	step("same-origin UI loads from the API and registers the user from token claims (201)");

	await page.getByLabel("Target Audience (Respondent Type)").fill("Developers");
	await page.getByLabel("Question (Survey Topic)").fill(question);
	await page.getByRole("spinbutton", { name: "Number of Respondents" }).fill("30");
	await page.getByRole("textbox", { name: "#1", exact: true }).fill("Vim");
	await page.getByRole("spinbutton", { name: "Preferred Votes for #1" }).fill("20");
	await page.getByRole("button", { name: "Add Option" }).click();
	await page.getByRole("textbox", { name: "#2", exact: true }).fill("Emacs");
	await page.getByRole("button", { name: "Analyse Survey" }).click();
	await page.getByText("Survey Has Already Voted", { exact: true }).waitFor();
	await page.getByText("Rigging Advisory", { exact: true }).waitFor();
	await page.getByRole("checkbox", { name: /confirm that I want/ }).check();
	step("analysis warnings shown and acknowledged");

	await page.getByRole("button", { name: /Create Survey \(Despite/ }).click();
	await page.getByText(/Please try again|unexpected error/i).first().waitFor();
	const replay = page.waitForResponse((response) =>
		new URL(response.url()).pathname === "/v1/surveys" && response.request().method() === "POST");
	await page.getByRole("button", { name: /Create Survey \(Despite/ }).click();
	const replayed = await replay;
	assert.equal(replayed.status(), 201);
	assert.equal(replayed.headers()["idempotency-replayed"], "true");
	const creates = sent.filter(({ method, pathname }) => method === "POST" && pathname === "/v1/surveys");
	assert.equal(creates.length, 2);
	assert.equal(creates[1].headers["idempotency-key"], creates[0].headers["idempotency-key"]);
	const survey = await replayed.json();
	assert.equal(survey.numberOfRespondents, 30);
	assert.deepEqual(
		Object.fromEntries(survey.options.map((option) => [option.optionText, option.numberOfVotes])),
		{ Vim: 20, Emacs: 0 },
	);
	step(`lost create response retried with the same key and replayed survey ${survey.id}; 10 of 30 votes stay unassigned`);

	const detail = page.getByRole("region", { name: "Survey Results" });
	await detail.getByText(question).waitFor();
	const read = page.waitForResponse((response) =>
		new URL(response.url()).pathname === `/v1/surveys/${survey.id}` && response.request().method() === "GET");
	await page.getByRole("button", { name: "Get Survey", exact: true }).click();
	assert.equal((await read).status(), 200);
	await page.getByRole("button", { name: "Get My Surveys" }).click();
	const rows = page.getByRole("row", { name: new RegExp(question.replace("?", "\\?")) });
	await rows.first().getByText("Vim", { exact: true }).waitFor();
	assert.equal(await rows.count(), 1);
	step("detail and list show the one survey");

	const otherUser = await signedIn(other);
	try {
		await otherUser.page.goto(base);
		await otherUser.page.getByRole("heading", { name: "Survey workspace" }).waitFor();
		await otherUser.page.getByRole("button", { name: "Get My Surveys" }).click();
		await otherUser.page.getByText("You have not created any surveys yet. :(").waitFor();
		await otherUser.page.getByPlaceholder("Enter survey ID number").fill(String(survey.id));
		await otherUser.page.getByRole("button", { name: "Get Survey", exact: true }).click();
		await otherUser.page.getByText("Looks like that survey does not exist").waitFor();
		const etag = (await api(`/${survey.id}`)).headers.get("etag");
		const foreignDelete = await api(`/${survey.id}`, { method: "DELETE", bearer: other, headers: { "If-Match": etag } });
		assert.equal(foreignDelete.status, 404);
	} finally {
		await otherUser.context.close();
	}
	step("a second user sees no surveys, gets 'does not exist' for the first user's ID and cannot delete it");

	const stale = await api(`/${survey.id}`, { method: "DELETE", headers: { "If-Match": '"AAAAAAAAAAA="' } });
	assert.equal(stale.status, 412);
	await rows.first().getByRole("button", { name: /Delete survey/ }).click();
	const deleted = page.waitForResponse((response) => response.request().method() === "DELETE");
	await page.getByRole("button", { name: "Delete", exact: true }).click();
	assert.equal((await deleted).status(), 204);
	await rows.first().waitFor({ state: "hidden" });
	await detail.waitFor({ state: "hidden" });
	const deletion = sent.find(({ method }) => method === "DELETE");
	assert.match(deletion.headers["if-match"], /^".+"$/);
	step("stale If-Match gets 412; the UI deletes with the listed ETag (204)");

	await page.getByRole("button", { name: "Log out (Smoke Owner)" }).click();
	await page.getByRole("button", { name: "Log in / Register" }).waitFor();
	assert.equal(sent[0].pathname, "/v1/surveys/registration");
	await context.close();
	step("sign-out clears the session");
	console.log("Browser smoke passed against the real API, SQL and a deterministic SystemOne fixture.");
} finally {
	await browser.close();
}
