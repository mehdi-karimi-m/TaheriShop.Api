import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  type ReactNode,
} from "react";
import { api, ApiError, message } from "./api";
import type { User } from "./types";
const SessionContext = createContext<{
  user: User | null;
  loading: boolean;
  error: string;
  refresh: () => Promise<void>;
} | null>(null);
export function SessionProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const refresh = useCallback(async () => {
    try {
      setUser(await api.get<User>("/auth/me"));
      setError("");
    } catch (error) {
      setUser(null);
      setError(
        error instanceof ApiError && error.status === 401 ? "" : message(error),
      );
    } finally {
      setLoading(false);
    }
  }, []);
  useEffect(() => {
    void refresh();
    const check = () => void refresh();
    window.addEventListener("session-check", check);
    return () => window.removeEventListener("session-check", check);
  }, [refresh]);
  return (
    <SessionContext value={{ user, loading, error, refresh }}>
      {children}
    </SessionContext>
  );
}
export function useSession() {
  return useContext(SessionContext)!;
}
