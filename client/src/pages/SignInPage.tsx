import { Card, Container, Text, Title } from "@mantine/core";
import logo from "../assets/logo/logo-stacked.svg";
import { SignInForm } from "../components/SignInForm";

export const SignInPage = () => (
  <Container component="main" size="xs" py="xl">
    <title>Sign in - Ornament Keeper</title>
    <Title order={1} mt="xl">
      <img src={logo} alt="Ornament Keeper" className="sign-in-logo" />
    </Title>
    <Text c="dimmed" ta="center" mt="sm" mb="xl">
      Sign in to see your collection
    </Text>
    <Card padding="lg" shadow="sm">
      <SignInForm />
    </Card>
  </Container>
);
