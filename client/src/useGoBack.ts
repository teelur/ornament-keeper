import { useNavigate } from "react-router";

/** Goes to the previous screen, or to the fallback when this is the first one opened. */
export function useGoBack(fallback: string) {
  const navigate = useNavigate();
  return () => {
    // The router numbers the screens. Unlike a location's key, this survives replacing the first one.
    const isFirstScreen = !window.history.state?.idx;
    return isFirstScreen ? navigate(fallback, { replace: true }) : navigate(-1);
  };
}
