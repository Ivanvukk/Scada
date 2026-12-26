import { Badge, makeStyles, tokens } from "@fluentui/react-components";

const useStyles = makeStyles({
  list: {
    display: "flex",
    flexWrap: "wrap",
    gap: tokens.spacingHorizontalXS,
    listStyleType: "none",
    margin: 0,
    padding: 0,
  },
});

/** Every text of an enumeration with the current value highlighted. */
// SDS-MLD-65 — List of value texts, current one filled, unknown number last
export function EnumValue({ options, current }: { options: readonly string[]; current: number }) {
  const styles = useStyles();
  return (
    <ul className={styles.list}>
      {options.map((text, value) => (
        <li key={text} aria-current={value === current ? "true" : undefined}>
          <Badge
            size="large"
            appearance={value === current ? "filled" : "outline"}
            color={value === current ? "brand" : "informative"}
          >
            {text}
          </Badge>
        </li>
      ))}
      {options[current] === undefined && <li>{current}</li>}
    </ul>
  );
}
