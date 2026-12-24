import { makeStyles, Title2, tokens } from "@fluentui/react-components";
import type { ReactNode } from "react";

const useStyles = makeStyles({
  row: {
    display: "flex",
    alignItems: "center",
    justifyContent: "space-between",
    gap: tokens.spacingHorizontalL,
  },
  actions: {
    display: "flex",
    gap: tokens.spacingHorizontalS,
  },
  stack: {
    display: "flex",
    flexDirection: "column",
    gap: tokens.spacingVerticalL,
  },
});

/** Props of {@link PageHeader}. */
export interface PageHeaderProps {
  title: string;
  /** Buttons shown on the right of the title. */
  actions?: ReactNode;
}

/** Title of a page with its action buttons in one row. */
// SDS-UI-66 — Title2 as h1 left, actions right
export function PageHeader({ title, actions }: PageHeaderProps) {
  const styles = useStyles();
  return (
    <div className={styles.row}>
      <Title2 as="h1">{title}</Title2>
      {actions !== undefined && <div className={styles.actions}>{actions}</div>}
    </div>
  );
}

/** One column of the parts of a page: header, messages, content, and pager. */
// SDS-UI-67 — Page parts in one column with spacingVerticalL gap
export function PageStack({ children }: { children: ReactNode }) {
  return <div className={useStyles().stack}>{children}</div>;
}
