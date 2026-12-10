import json
import os
import statistics
import sys
import time
import urllib.error
import urllib.request
import uuid

BASE = sys.argv[1].rstrip("/") if len(sys.argv) > 1 else os.environ["FSG_BASE_URL"].rstrip("/")
TOKEN = os.environ["FSG_TOKEN"]
ANALYSIS_CALLS = int(os.environ.get("FSG_ANALYSIS_CALLS", "10"))

SURVEY = {
    "surveyTopic": "Which editor should the team standardise on?",
    "respondentType": "Developers",
    "numberOfRespondents": 30,
    "surveyOptions": [
        {"optionText": "Vim", "preferredNumberOfVotes": 20},
        {"optionText": "Emacs", "preferredNumberOfVotes": 0},
    ],
}


def call(method, path, body=None, headers=None):
    request = urllib.request.Request(BASE + path, method=method, data=None if body is None else json.dumps(body).encode())
    request.add_header("Authorization", f"Bearer {TOKEN}")
    if body is not None:
        request.add_header("Content-Type", "application/json")
    for name, value in (headers or {}).items():
        request.add_header(name, value)
    started = time.monotonic()
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            status, response_headers, payload = response.status, response.headers, response.read()
    except urllib.error.HTTPError as error:
        status, response_headers, payload = error.code, error.headers, error.read()
    elapsed = time.monotonic() - started
    data = json.loads(payload) if payload and "json" in (response_headers.get("Content-Type") or "") else None
    return status, response_headers, data, elapsed


def check(label, condition, detail=""):
    print(f"{'ok  ' if condition else 'FAIL'} {label}{f' ({detail})' if detail else ''}")
    if not condition:
        sys.exit(1)


status, _, user, _ = call("POST", "/v1/surveys/registration", headers={"Idempotency-Key": str(uuid.uuid4())})
check("registration from token claims", status in (200, 201), f"{status}, user {user and user.get('id')}")

timings = []
warnings = None
for attempt in range(ANALYSIS_CALLS):
    analysis = {key: SURVEY[key] for key in ("surveyTopic", "respondentType", "surveyOptions")}
    status, _, result, elapsed = call("POST", "/v1/surveys/analysis", analysis, {"Idempotency-Key": str(uuid.uuid4())})
    check(f"live analysis {attempt + 1}/{ANALYSIS_CALLS}", status == 200, f"{status} in {elapsed:.2f}s")
    timings.append(elapsed)
    warnings = result
print(f"     analysis latency p50 {statistics.median(timings):.2f}s, max {max(timings):.2f}s, min {min(timings):.2f}s")
print(f"     last analysis result: {json.dumps(warnings)}")

key = str(uuid.uuid4())
status, headers, created, _ = call("POST", "/v1/surveys", SURVEY, {"Idempotency-Key": key})
check("create", status == 201, f"{status}, survey {created and created.get('id')}, ETag {headers.get('ETag')}")
votes = {option["optionText"]: option["numberOfVotes"] for option in created["options"]}
check("fixed distribution leaves respondents unassigned", votes == {"Vim": 20, "Emacs": 0}, json.dumps(votes))

status, headers, replayed, _ = call("POST", "/v1/surveys", SURVEY, {"Idempotency-Key": key})
check("create retry replays", status == 201 and headers.get("Idempotency-Replayed") == "true" and replayed["id"] == created["id"],
      f"{status}, Idempotency-Replayed {headers.get('Idempotency-Replayed')}")

status, _, listed, _ = call("GET", "/v1/surveys")
row = next((survey for survey in listed or [] if survey["id"] == created["id"]), None)
check("list shows the survey once", status == 200 and row is not None and sum(s["id"] == created["id"] for s in listed) == 1, f"{status}")

status, _, _, _ = call("DELETE", f"/v1/surveys/{created['id']}", headers={"If-Match": '"stale"'})
check("stale If-Match is refused", status == 412, f"{status}")

status, _, _, _ = call("DELETE", f"/v1/surveys/{created['id']}", headers={"If-Match": row["eTag"]})
check("conditional delete", status == 204, f"{status}")

status, _, _, _ = call("GET", f"/v1/surveys/{created['id']}")
check("deleted survey is gone", status == 404, f"{status}")

print(f"Deployed checks passed against {BASE}; survey {created['id']} published SurveyCreatedV1 at {created['createdOn']}.")
