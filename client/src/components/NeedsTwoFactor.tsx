import { Button, Card, Container, Stack, Text } from "@mantine/core";
import { Link } from "react-router";
import { PageHeader } from "./PageHeader";

/** Shown to admins in place of an admin page until they turn two-step sign-in on. */
export const NeedsTwoFactor = ({ title }: { title: string }) => (
  <Container component="main" size="xs" py="md">
    <PageHeader title={title} />
    <Card padding="lg" shadow="sm">
      <Stack>
        <Text>Admins need two-step sign-in to use this page, because it affects other people.</Text>
        <Button component={Link} to="/security">
          Set it up
        </Button>
      </Stack>
    </Card>
  </Container>
);
