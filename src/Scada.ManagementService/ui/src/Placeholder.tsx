import { Title1 } from "@fluentui/react-components";

/** Placeholder of a screen that a later run builds. */
// SDS-UI-50, SDS-UI-51 — Route placeholder built from Fluent components
export function Placeholder({ title }: { title: string }) {
  return <Title1 as="h1">{title}</Title1>;
}
