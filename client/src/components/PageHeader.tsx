import { Button, Title } from "@mantine/core";
import { useGoBack } from "../useGoBack";

/** The top of every screen except the first: a way back, then the title. */
export function PageHeader({ title, backTo = "/" }: { title: string; backTo?: string }) {
  const goBack = useGoBack(backTo);
  return (
    <>
      <title>{`${title} - Ornament Keeper`}</title>
      <Button variant="subtle" px="xs" ml="-xs" onClick={goBack}>
        ‹ Back
      </Button>
      <Title order={1} mt="xs" mb="md" className="typed-text">
        {title}
      </Title>
    </>
  );
}
