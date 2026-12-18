import { useQuery } from "@tanstack/react-query";
import { ApiError } from "../api/ApiError";
import { createApiClient } from "../api/createApiClient";
import { dataForStatus } from "../api/fetchApi";
import { getVersionInformation } from "../api/generated";

const requestApi = createApiClient();

const badge =
	"border-2 border-line bg-panel px-2 py-0.5 font-mono text-xs uppercase text-paper";

const VersionInfo = () => {
	const version = useQuery({
		queryKey: ["api-version"],
		staleTime: Infinity,
		queryFn: async ({ signal }) => {
			const response = await requestApi(getVersionInformation, { signal });
			const data = dataForStatus(response, 200);
			if (data !== undefined) return data;
			throw new ApiError("API version unavailable", response.status);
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
