import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import App from "./App.tsx";
import "./index.css";
import { ApiQueryProvider } from "./api/ApiQueryProvider";
import { IdentityProvider } from "./auth/identity";

const rootElement = document.getElementById("root");

if (!rootElement) {
	throw new Error("Root element not found");
}

createRoot(rootElement).render(
	<StrictMode>
		<IdentityProvider>
			<ApiQueryProvider>
				<App />
			</ApiQueryProvider>
		</IdentityProvider>
	</StrictMode>,
);
