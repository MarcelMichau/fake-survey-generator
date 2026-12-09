# Package candidate images before deployment validation

Trusted main builds can publish a candidate image while validation runs. Live changes wait for validation and SQL migrations. The packaging job resolves the pushed image once and deployment consumes the immutable digest. The qualified remote image lets azd skip building and pushing, while infrastructure receives the version separately to derive a unique revision suffix. Keep revision names within the Container Apps length limit and preserve build and attempt identity in the suffix input.

Hosted jobs retrieve their own deployment outputs so credentials in the local azd environment never become artifacts. Jobs still install the .NET SDK where azd initializes C# user secrets or resolves the C# service for a prebuilt image. Fetch only the migration artifact in the migration job.
