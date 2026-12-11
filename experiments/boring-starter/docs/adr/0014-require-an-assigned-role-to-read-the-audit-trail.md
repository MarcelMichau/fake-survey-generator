# Require an assigned role to read the audit trail

External ID users can't consent to scopes. An administrator consents for the whole tenant, so once the API docs client has `Surveys.Audit.Read`, every customer who signs in to the docs would hold it. The audit endpoint therefore asks for more: a delegated caller needs the scope and the `Surveys.Auditor` app role, which is assigned to named users in the External ID tenant (`scripts/external-id.cs assign-auditor`). Services keep using the `Surveys.Audit.Read.All` app role alone.

`RequirePermission(permission, userRole)` adds the rule, `IModule.UserRoles` lists roles for the setup script to register, and the authorization matrix expects 403 for a user with the scope but not the role. The extra policy checks the scope, the role and authentication itself: with only the role check added, the endpoint stopped enforcing the starter's scope-or-app-role rule, and anonymous requests reached the audit trail.

Since the starter refresh to `7f2f733` the starter ships this rule itself: `RequirePermission(SurveysPermissions.AuditRead, SurveysRoles.Auditor)` builds one policy with authentication, scope and role requirements, and `entra.bicep` registers module user roles in the workforce tenant too.
