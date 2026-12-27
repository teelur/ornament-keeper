import { Button, Container, Text, Title } from "@mantine/core";
import { Link } from "react-router";

export const NotFoundPage = () => (
  <Container component="main" size="xs" py="xl">
    <title>Not found - Ornament Keeper</title>
    <Title order={1}>Not found</Title>
    <Text my="md">This ornament or page is not in your collection. It may have been deleted.</Text>
    <Button component={Link} to="/" replace>
      Go to my ornaments
    </Button>
  </Container>
);
