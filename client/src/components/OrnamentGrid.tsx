import { Badge, Card, SimpleGrid, Text } from "@mantine/core";
import { memo } from "react";
import { Link } from "react-router";
import type { Ornament } from "../api";
import { describeOrnament, editionLabel } from "../describeOrnament";
import { Photo } from "./Photo";

const OrnamentCard = memo(function OrnamentCard({ ornament }: { ornament: Ornament }) {
  return (
    <Card component={Link} to={`/ornaments/${ornament.id}`} padding="sm" shadow="xs" h="100%">
      <Card.Section className="card-photo">
        <Photo ornament={ornament} size="thumbnail" />
      </Card.Section>
      <Text fw={650} mt="xs" lh={1.3} className="typed-text">{ornament.name}</Text>
      <Text size="sm" c="dimmed" className="typed-text">{describeOrnament(ornament)}</Text>
      {ornament.isSpecialEdition && (
        <Badge variant="light" tt="none" size="lg" mt={6} maw="100%">{editionLabel(ornament)}</Badge>
      )}
    </Card>
  );
});

// Remembered, so typing in the search field does not redraw every card.
export const OrnamentGrid = memo(function OrnamentGrid({ pages }: { pages: { items: Ornament[] }[] }) {
  return (
    <SimpleGrid component="ul" cols={{ base: 2, sm: 3 }} spacing="sm" p={0} m={0} style={{ listStyle: "none" }}>
      {pages.flatMap(({ items }) => items).map((ornament) => (
        <li key={ornament.id}>
          <OrnamentCard ornament={ornament} />
        </li>
      ))}
    </SimpleGrid>
  );
});
