const badge =
	"border-2 border-line bg-panel px-2 py-0.5 font-mono text-xs uppercase text-paper";

const VersionInfo = () => (
	<span className={badge} data-test="version-info">
		UI Version: {import.meta.env.VITE_APP_VERSION}
	</span>
);

export default VersionInfo;
