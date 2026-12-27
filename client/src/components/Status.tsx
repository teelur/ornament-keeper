import { Alert, Button, Center, Loader } from "@mantine/core";
import { describeError } from "../api";

export const Loading = () => (
  <Center py="xl">
    <Loader aria-label="Loading" role="status" />
  </Center>
);

export function ErrorMessage({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  return (
    <Alert color="red" role="alert" styles={{ message: { fontSize: "1rem" } }}>
      {describeError(error)}
      {onRetry && (
        <Button variant="default" mt="sm" display="block" onClick={onRetry}>
          Try again
        </Button>
      )}
    </Alert>
  );
}
