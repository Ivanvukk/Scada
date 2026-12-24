import { makeStyles, Subtitle1, Tab, TabList, tokens } from "@fluentui/react-components";
import { Outlet, useLocation } from "react-router";
import { texts } from "./texts";

const useStyles = makeStyles({
  header: {
    display: "flex",
    alignItems: "center",
    gap: tokens.spacingHorizontalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
    paddingBlock: tokens.spacingVerticalS,
    backgroundColor: tokens.colorNeutralBackground2,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  content: {
    maxWidth: "1200px",
    paddingBlock: tokens.spacingVerticalXXL,
    paddingInline: tokens.spacingHorizontalXXL,
  },
});

/** Header bar with the tabs, and the current screen below it. */
// SDS-PUI-07 — Header bar with title and tabs above the Outlet
export function AppShell() {
  const styles = useStyles();
  const { pathname } = useLocation();

  return (
    <>
      <header className={styles.header}>
        <Subtitle1>{texts.appTitle}</Subtitle1>
        {
          // SDS-JOB-64 — Jobs tab selected on the path /
          <TabList selectedValue={pathname === "/" ? "jobs" : null}>
            {
              // SDS-PUI-07, SDS-JOB-63 — Single tab Jobs
              <Tab value="jobs">{texts.tabs.jobs}</Tab>
            }
          </TabList>
        }
      </header>
      <main className={styles.content}>
        <Outlet />
      </main>
    </>
  );
}
