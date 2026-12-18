import { useQuery } from "@tanstack/react-query";
import { ApiError } from "../api/ApiError";
import { getFakeSurveyGeneratorAPI } from "../api/generated";

const { getVersionInformation } = getFakeSurveyGeneratorAPI();

const badge =
	"border-2 border-line bg-panel px-2 py-0.5 font-mono text-xs uppercase text-paper";

const VersionInfo = () => {
	const version = useQuery({
		queryKey: ["api-version"],
		staleTime: Infinity,
		queryFn: async ({ signal }) => {
			const { data, status } = await getVersionInformation({
				signal,
			});
			if (status !== 200 || !data?.assemblyFileVersion)
				throw new ApiError("API version unavailable", status);
			return data;
		},
	});

	return (
		<>
			<span className={badge}>
				UI Version: {import.meta.env.VITE_APP_VERSION}
			</span>

			<span className={badge}>
				{version.isPending ? (
					<span data-test="version-info">Loading API Version...</span>
				) : (
					<span data-test="version-info">
						API Version: {version.data?.assemblyFileVersion ?? "unavailable"}
					</span>
				)}
			</span>
		</>
	);
};
export default VersionInfo;
