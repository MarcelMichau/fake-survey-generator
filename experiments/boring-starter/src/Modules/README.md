# Modules

One folder per module, each with two projects (see [Add a module](../../README.md#add-a-module)):

```
src/Modules/<Module>/
  FakeSurveyGenerator.<Module>/             # the module: internal by default; only <Module>Module (its IModule) is public
  FakeSurveyGenerator.<Module>.Contracts/   # public surface: integration events, permissions, query API
```

Add a module from the repository root with `dotnet new boring-module -n <Module> --allow-scripts yes` (install it first with
`dotnet new install ./templates/module`; see the README), then add the line it prints to `ModuleCatalog.All` in
`FakeSurveyGenerator.Modules/ModuleCatalog.cs`. That list is the only place modules are registered: the hosts and the AppHost loop
over it, and only `FakeSurveyGenerator.Modules` references the modules. The architecture tests fail until every module is listed.
