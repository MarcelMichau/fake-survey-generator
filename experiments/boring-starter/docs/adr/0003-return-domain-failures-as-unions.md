# Return domain failures as unions from one survey factory

FSG builds a survey in steps (constructor, options one at a time, then a separate outcome call), and each step can throw. The port follows the starter's convention for expected failures: `Survey.Create` validates, adds options and distributes votes in one call and returns `CreateSurveyOutcome(Survey, RuleBrokenError)`, so an invalid survey never exists. `NonEmptyString.Create` and `User.Register` return unions the same way. Null arguments still throw.

Input limits are checked by data annotations on the request records and return 400 with field errors. Cross-field rules are checked only in the domain and return 422 with stable `surveys.*` codes: duplicate options, preferred votes above the respondent count, and no options. Votes are calculated once, at creation. Recalculating an existing survey and the half-built states that FSG tests (an option added before a failing one) no longer exist.
