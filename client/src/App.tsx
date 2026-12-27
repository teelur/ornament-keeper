import { Container, MantineProvider, Modal, Text } from "@mantine/core";
import { Notifications } from "@mantine/notifications";
import { QueryClient, QueryClientProvider, useQuery } from "@tanstack/react-query";
import { RouterProvider } from "react-router";
import { ErrorMessage, Loading } from "./components/Status";
import { SignInForm } from "./components/SignInForm";
import { SignInPage } from "./pages/SignInPage";
import { userQuery } from "./queries";
import type { createAppRouter } from "./routes";
import { theme } from "./theme";

type Router = ReturnType<typeof createAppRouter>;

export function App({ queryClient, router }: { queryClient: QueryClient; router: Router }) {
  return (
    <MantineProvider theme={theme}>
      <QueryClientProvider client={queryClient}>
        <Notifications position="top-center" />
        <Screens router={router} />
      </QueryClientProvider>
    </MantineProvider>
  );
}

function Screens({ router }: { router: Router }) {
  const { data: user, error, refetch } = useQuery(userQuery);

  if (user === undefined) {
    return <Container py="xl">{error ? <ErrorMessage error={error} onRetry={refetch} /> : <Loading />}</Container>;
  }
  if (user === null) return <SignInPage />;

  return (
    <>
      {/* The key starts over when a different person signs in. */}
      <RouterProvider key={user.email} router={router} />
      <Modal opened={user.expired} onClose={() => {}} title="Sign in again" fullScreen
        withCloseButton={false} closeOnEscape={false}>
        <Text mb="md">You were signed out. Anything you were typing is still here.</Text>
        <SignInForm />
      </Modal>
    </>
  );
}
