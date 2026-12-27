import { useLocation, useNavigate } from "react-router";

/** Goes to the previous screen, or to the fallback when this is the first one opened. */
export function useGoBack(fallback: string) {
  const navigate = useNavigate();
  const isFirstScreen = useLocation().key === "default";
  return () => (isFirstScreen ? navigate(fallback, { replace: true }) : navigate(-1));
}
