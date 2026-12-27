import { Container } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { OrnamentForm } from "../components/OrnamentForm";
import { PageHeader } from "../components/PageHeader";
import { useGoBack } from "../useGoBack";

export function AddPage() {
  const goBack = useGoBack("/");
  return (
    <Container component="main" size="xs" py="md">
      <PageHeader title="Add an ornament" />
      <OrnamentForm
        onSaved={(ornament, addAnother) => {
          notifications.show({ title: "Saved", message: `${ornament.name} is in your collection.` });
          if (!addAnother) goBack();
        }}
      />
    </Container>
  );
}
