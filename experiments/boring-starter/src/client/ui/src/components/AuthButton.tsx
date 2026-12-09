import { useIdentity } from "../auth/identity";
import { faSignInAlt, faSignOutAlt } from "@fortawesome/free-solid-svg-icons";
import { FontAwesomeIcon } from "@fortawesome/react-fontawesome";

const AuthButton = () => {
	const { isAuthenticated, loginWithRedirect, logout, isLoading, user } =
		useIdentity();

	const commonClasses =
		"brutal-button brutal-button--secondary text-base! whitespace-normal text-center";

	return (
		<span>
			{isLoading && (
				<button
					disabled
					className={`${commonClasses} cursor-not-allowed`}
					type="button"
					onClick={() => loginWithRedirect()}
				>
					Logging in...
				</button>
			)}

			{!isAuthenticated && !isLoading && (
				<button
					className={commonClasses}
					type="button"
					onClick={() => loginWithRedirect()}
				>
					Log in / Register <FontAwesomeIcon icon={faSignInAlt} />
				</button>
			)}

			{isAuthenticated && !isLoading && (
				<button
					className={commonClasses}
					type="button"
					onClick={() => logout()}
				>
					Log out ({user?.name}) <FontAwesomeIcon icon={faSignOutAlt} />
				</button>
			)}
		</span>
	);
};

export default AuthButton;
