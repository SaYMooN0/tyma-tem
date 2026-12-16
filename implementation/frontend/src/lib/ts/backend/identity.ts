import { ApiBackendService } from "../backend-service";
import type { Failure } from "../backend-result";
export interface User {
  userId: string;
  firstName: string;
  lastName: string;
  middleName: string;
  role: "Teacher" | "Student";
  groupId?: string | null;
}
export interface GroupSummary {
  groupId: string;
  studentCount: number;
}
export interface Identity {
  user: User;
  token: string;
}
export type Mode = "login" | "register-teacher" | "register-student";
type Credentials = {
  login: string;
  password: string;
  firstName?: string;
  lastName?: string;
  middleName?: string;
  teacherSecretCode?: string;
  groupId?: string;
};
class IdentityService extends ApiBackendService {
  constructor() {
    super("identity-service");
  }
  checkLogin(f: typeof fetch, login: string) {
    return this.POST<Failure, { available: true }>(f, "/check-login", { login });
  }
  authenticate(f: typeof fetch, mode: Mode, credentials: Credentials) {
    return this.POST<Failure, Identity>(f, "/" + mode, credentials);
  }
  students(
    f: typeof fetch,
    token: string,
    query: string,
    page: number,
    pageSize: number,
    signal?: AbortSignal,
    groupId?: string
  ) {
    const params = new URLSearchParams({ role: "Student", q: query, page: String(page), pageSize: String(pageSize) });
    if (groupId) params.set("groupId", groupId);
    return this.GET<Failure, { items: User[]; total: number }>(f, "/users?" + params, { token, signal });
  }
  groups(f: typeof fetch, token: string, query: string, page: number, pageSize: number, signal?: AbortSignal) {
    const params = new URLSearchParams({ q: query, page: String(page), pageSize: String(pageSize) });
    return this.GET<Failure, { items: GroupSummary[]; total: number }>(f, "/groups?" + params, { token, signal });
  }
  usersByIds(f: typeof fetch, token: string, ids: string[], signal?: AbortSignal) {
    return this.POST<Failure, { items: User[] }>(f, "/users/by-ids", { ids }, { token, signal });
  }
  groupsByIds(f: typeof fetch, token: string, ids: string[], signal?: AbortSignal) {
    return this.POST<Failure, { items: GroupSummary[] }>(f, "/groups/by-ids", { ids }, { token, signal });
  }
  user(f: typeof fetch, token: string, id: string) {
    return this.GET<Failure, User>(f, "/users/" + id, { token });
  }
}
export const ApiIdentityService = new IdentityService();
