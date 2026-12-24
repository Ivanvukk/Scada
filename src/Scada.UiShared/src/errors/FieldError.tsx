import { Field, InfoLabel, type FieldProps, type LabelProps } from "@fluentui/react-components";

/** Props of {@link FieldError}. */
export interface FieldErrorProps {
  /** Item name as the interface names it in the errors member. */
  name: string;
  label: string;
  errors: Record<string, string[]> | undefined;
  /** Help shown in an InfoLabel popup next to the label. */
  info?: string;
  /** The control, or a render function that applies the field props to a custom control. */
  children: FieldProps["children"];
}

/** A Fluent Field that shows the reported messages of its item name. */
// SDS-UI-42 — Messages of the item name as Field validationMessage
export function FieldError({ name, label, errors, info, children }: FieldErrorProps) {
  const messages = errors?.[name];
  // SDS-UI-160 — InfoLabel with the help popup when help is given
  const labelSlot =
    info === undefined
      ? label
      : {
          children: (_: unknown, labelProps: LabelProps) => (
            <InfoLabel {...labelProps} info={info}>
              {label}
            </InfoLabel>
          ),
        };
  return (
    <Field label={labelSlot} validationMessage={messages?.length ? messages.join(" ") : undefined}>
      {children}
    </Field>
  );
}
