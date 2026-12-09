# Keep local deployment credentials out of source control

Ignore local Azure publishing settings, database scripts and signing keys because they can contain unencrypted connection strings, credentials or private signing material. The legacy NuGet packages directory is ignored with an exception for build targets that MSBuild needs. These patterns remain explicit in the repository ignore files.
