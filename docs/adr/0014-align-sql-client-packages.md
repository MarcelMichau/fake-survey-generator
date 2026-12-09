# Keep SQL client packages aligned

Upgrade Microsoft.Data.SqlClient and Microsoft.Data.SqlClient.Extensions.Azure together because they share an integration boundary. The compatibility problem is tracked in [dotnet/SqlClient#4492](https://github.com/dotnet/SqlClient/issues/4492).
