import type { Ornament } from "./api";

export const describeOrnament = ({ year, series }: Ornament) =>
  [year, series?.name ?? "One-off"].filter(Boolean).join(" · ");

export const editionLabel = ({ editionName }: Ornament) => editionName ?? "Special edition";
