import { Card, Container, Text, Title } from "@mantine/core";
import { SignInForm } from "../components/SignInForm";

export const SignInPage = () => (
  <Container component="main" size="xs" py="xl">
    <title>Sign in - Ornament Keeper</title>
    <Title order={1} ta="center" mt="xl">
      Ornament Keeper
    </Title>
    <Text c="dimmed" ta="center" mb="xl">
      Sign in to see your collection
    </Text>
    <Card padding="lg" shadow="sm">
      <SignInForm />
    </Card>
  </Container>
);
