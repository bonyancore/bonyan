"use client";

import * as React from "react";

type CrumbLabelContextValue = {
  labels: Record<string, string>;
  setLabel: (id: string, label: string) => void;
  clearLabel: (id: string) => void;
};

const CrumbLabelContext = React.createContext<CrumbLabelContextValue | null>(null);

export function CrumbLabelProvider({ children }: { children: React.ReactNode }) {
  const [labels, setLabels] = React.useState<Record<string, string>>({});

  const setLabel = React.useCallback((id: string, label: string) => {
    setLabels((prev) => (prev[id] === label ? prev : { ...prev, [id]: label }));
  }, []);

  const clearLabel = React.useCallback((id: string) => {
    setLabels((prev) => {
      if (!(id in prev)) {
        return prev;
      }
      const next = { ...prev };
      delete next[id];
      return next;
    });
  }, []);

  const value = React.useMemo(
    () => ({ labels, setLabel, clearLabel }),
    [labels, setLabel, clearLabel],
  );

  return (
    <CrumbLabelContext.Provider value={value}>
      {children}
    </CrumbLabelContext.Provider>
  );
}

export function useCrumbLabel(id: string | undefined, label: string | undefined) {
  const ctx = React.useContext(CrumbLabelContext);
  const setLabel = ctx?.setLabel;
  const clearLabel = ctx?.clearLabel;

  React.useEffect(() => {
    if (!id || !label || !setLabel || !clearLabel) {
      return;
    }
    setLabel(id, label);
    return () => {
      clearLabel(id);
    };
  }, [id, label, setLabel, clearLabel]);
}

export function useCrumbLabels(): Record<string, string> {
  return React.useContext(CrumbLabelContext)?.labels ?? {};
}
