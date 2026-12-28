"use client";

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { useQuery } from "@tanstack/react-query";
import { fetchMyPermissions } from "@/features/auth/api";
import { useAuthStore } from "@/features/auth/store";
import type { ProjectScopeDto } from "@/features/auth/types";
import { tenantQueryKey } from "@/features/tenancy";
import { listProjects, type ProjectSummary } from "./api";

const STORAGE_KEY = "bonyan_active_project";

function readStoredProjectId(): string | null {
  try {
    return typeof window !== "undefined" ? window.localStorage.getItem(STORAGE_KEY) : null;
  } catch {
    return null;
  }
}

function writeStoredProjectId(id: string | null) {
  try {
    if (typeof window === "undefined") {
      return;
    }
    if (id) {
      window.localStorage.setItem(STORAGE_KEY, id);
    } else {
      window.localStorage.removeItem(STORAGE_KEY);
    }
  } catch {
    return;
  }
}

interface ActiveProjectContextValue {
  projects: ProjectSummary[];
  activeProject: ProjectSummary | null;
  activeProjectId: string | null;
  setActiveProjectId: (id: string | null) => void;
  /**
   * Switch to an accessible project and wait for its permission context to refresh.
   * Returns false (and keeps the previous project) when the project is not accessible
   * or its permissions cannot be loaded.
   */
  activateProject: (id: string) => Promise<boolean>;
  isLoading: boolean;
  isSwitching: boolean;
}

const ActiveProjectContext = createContext<ActiveProjectContextValue>({
  projects: [],
  activeProject: null,
  activeProjectId: null,
  setActiveProjectId: () => undefined,
  activateProject: async () => false,
  isLoading: false,
  isSwitching: false,
});

export function ActiveProjectProvider({ children }: { children: ReactNode }) {
  const status = useAuthStore((s) => s.status);
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const hasProjectViewAll = useAuthStore((s) => s.hasProjectViewAll);
  const visibleProjectIds = useAuthStore((s) => s.visibleProjectIds);
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);

  const [selectedId, setSelectedId] = useState<string | null>(() => readStoredProjectId());
  const [isSwitching, setIsSwitching] = useState(false);
  const permRequestSeqRef = useRef(0);
  const loadedPermProjectRef = useRef<string | null>(null);

  const { data, isLoading } = useQuery({
    queryKey: tenantQueryKey(tenantId, "projects", "active-list"),
    queryFn: ({ signal }) => listProjects({ limit: 50 }, signal),
    enabled: status === "authenticated" && Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
  });

  const projects = useMemo(() => {
    const all = data?.data.items ?? [];
    if (hasProjectViewAll || visibleProjectIds.length === 0) {
      return all;
    }
    const allowed = new Set(visibleProjectIds);
    return all.filter((p) => allowed.has(p.id));
  }, [data, hasProjectViewAll, visibleProjectIds]);

  const activeProject = useMemo(() => {
    if (projects.length === 0) {
      return null;
    }
    return projects.find((p) => p.id === selectedId) ?? projects[0];
  }, [projects, selectedId]);

  const activeProjectId = activeProject?.id ?? null;

  // Clear a stale/invalid stored selection once the project list has loaded.
  // The in-memory selection is derived via activeProject below, so we only
  // need to reconcile the persisted value here (no state update in the effect).
  useEffect(() => {
    if (isLoading || projects.length === 0) {
      return;
    }
    if (selectedId && !projects.some((p) => p.id === selectedId)) {
      writeStoredProjectId(projects[0]?.id ?? null);
    }
  }, [isLoading, projects, selectedId]);

  const setActiveProjectId = useCallback((id: string | null) => {
    setSelectedId(id);
    writeStoredProjectId(id);
  }, []);

  const activateProject = useCallback(
    async (id: string): Promise<boolean> => {
      if (!projects.some((p) => p.id === id)) {
        return false;
      }
      if (id === activeProject?.id && loadedPermProjectRef.current === id) {
        return true;
      }
      const seq = ++permRequestSeqRef.current;
      setIsSwitching(true);
      try {
        const perms = await fetchMyPermissions(id);
        if (seq !== permRequestSeqRef.current) {
          // A newer project switch superseded this request.
          return false;
        }
        loadedPermProjectRef.current = id;
        setProjectPermissions(perms);
        setSelectedId(id);
        writeStoredProjectId(id);
        return true;
      } catch {
        return false;
      } finally {
        if (seq === permRequestSeqRef.current) {
          setIsSwitching(false);
        }
      }
    },
    [projects, activeProject?.id, setProjectPermissions],
  );

  useEffect(() => {
    if (status !== "authenticated" || !activeProjectId) {
      return;
    }
    if (loadedPermProjectRef.current === activeProjectId) {
      return;
    }
    const seq = ++permRequestSeqRef.current;
    fetchMyPermissions(activeProjectId)
      .then((perms) => {
        if (seq === permRequestSeqRef.current) {
          loadedPermProjectRef.current = activeProjectId;
          setProjectPermissions(perms);
        }
      })
      .catch(() => undefined);
  }, [status, activeProjectId, setProjectPermissions]);

  const value = useMemo<ActiveProjectContextValue>(
    () => ({
      projects,
      activeProject,
      activeProjectId,
      setActiveProjectId,
      activateProject,
      isLoading,
      isSwitching,
    }),
    [projects, activeProject, activeProjectId, setActiveProjectId, activateProject, isLoading, isSwitching],
  );

  return (
    <ActiveProjectContext.Provider value={value}>
      {children}
    </ActiveProjectContext.Provider>
  );
}

export function useActiveProject(): ActiveProjectContextValue {
  return useContext(ActiveProjectContext);
}

export function useProjectScope(): {
  projectScope: ProjectScopeDto | null;
  canSeeCosts: boolean;
  limits: Record<string, number>;
} {
  const projectScope = useAuthStore((s) => s.projectScope);
  return {
    projectScope,
    canSeeCosts: projectScope?.canSeeCosts ?? true,
    limits: projectScope?.limits ?? {},
  };
}
