import { Field, type FieldProps } from "@fluentui/react-components";

/** Props of {@link FieldError}. */
export interface FieldErrorProps {
  /** Item name as the interface names it in the errors member. */
  name: string;
  label: string;
  errors: Record<string, string[]> | undefined;
  /** The control, or a render function that applies the field props to a custom control. */
  children: FieldProps["children"];
}

/** A Fluent Field that shows the reported messages of its item name. */
// SDS-UI-42 — Messages of the item name as Field validationMessage
export function FieldError({ name, label, errors, children }: FieldErrorProps) {
  const messages = errors?.[name];
  return (
    <Field label={label} validationMessage={messages?.length ? messages.join(" ") : undefined}>
      {children}
    </Field>
  );
}
