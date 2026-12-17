import { PageHeader, PageStack } from "./PageHeader";

/** Placeholder of a screen that a later run builds. */
// SDS-UI-50, SDS-UI-51, SDS-UI-67 — Route placeholder built from Fluent components
export function Placeholder({ title }: { title: string }) {
  return (
    <PageStack>
      <PageHeader title={title} />
    </PageStack>
  );
}
