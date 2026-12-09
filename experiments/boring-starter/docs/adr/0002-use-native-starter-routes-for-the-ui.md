# Use the starter's native routes for the UI

The React UI calls the starter's versioned API (`/v1/surveys`) directly, with no compatibility layer for FSG's `/api` routes. Its types are generated from the committed `openapi/v1.json`, which the contract tests keep equal to the running API, and `npm run check:api` fails when the generated file drifts. Generation lives in `tools/api-contracts` because `openapi-typescript` needs TypeScript 5 while the UI uses TypeScript 7. Request defaults are not treated as required (`defaultNonNullable: false`).

The API uses strict JSON number handling, as FSG does, so integers are `integer` in the document and `number` in TypeScript, not `integer | string`.

Existing `/api` consumers, user lookup, registration status and the API version badge are not served. Whether to keep or retire each one is decided in the remaining-parity milestone.
