import { useIdentity } from "./auth/identity";
import type React from "react";
import { useState } from "react";
import Alert from "./components/Alert";
import { AnnouncementProvider } from "./components/Announcements";
import Button from "./components/Button";
import CreateSurvey from "./components/CreateSurvey";
import Footer from "./components/Footer";
import GetSurvey from "./components/GetSurvey";
import MySurveys from "./components/MySurveys";
import NavBar from "./components/NavBar";
import Splash from "./components/Splash";
import { useUserRegistration } from "./hooks/useUserRegistration";

const App = (): React.JSX.Element => {
	const [newSurveyId, setNewSurveyId] = useState<number | null>(null);
	const { isAuthenticated, isLoading } = useIdentity();
	const registration = useUserRegistration();
	const loading = isLoading || !registration.isSuccess;

	return (
		<AnnouncementProvider>
			<div className="flex min-h-screen flex-col">
				<a href="#main-content" className="skip-link">
					Skip to main content
				</a>
				<div className="flex-1 w-full max-w-[1600px] mx-auto px-4 sm:px-6 lg:px-8">
					<NavBar />
					<main aria-labelledby="main-content">
						{!isAuthenticated && !isLoading ? (
							<Splash />
						) : (
							<>
								<h1
									id="main-content"
									tabIndex={-1}
									className="display-title mt-6 text-4xl"
								>
									Survey workspace
								</h1>
								<div className="grid grid-cols-1 md:grid-cols-2 gap-5 lg:gap-6 my-5 lg:my-6">
									<div>
										<CreateSurvey
											loading={loading}
											onSurveyCreated={setNewSurveyId}
										/>
									</div>
									<div>
										<GetSurvey loading={loading} newSurveyId={newSurveyId} />
										{registration.isError && (
											<div className="space-y-3">
												<Alert
													type="error"
													title="Oh no! Something did not go as planned."
													message={registration.error.message}
												/>
												<Button
													actionType="secondary"
													onClick={() => void registration.refetch()}
													disabled={registration.isFetching}
												>
													Retry registration
												</Button>
											</div>
										)}
									</div>
									<div className="md:col-span-2">
										<MySurveys loading={loading} />
									</div>
								</div>
							</>
						)}
					</main>
				</div>
				<div className="shrink-0">
					<Footer />
				</div>
			</div>
		</AnnouncementProvider>
	);
};

export default App;
