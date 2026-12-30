import { vi } from "vitest";
import type { Account, BackupRun, Ornament, OrnamentInput, Series } from "./api";

/** A small stand-in for the API that remembers changes, so tests can use whole screens. */
export function fakeApi(options: { signedIn?: boolean; twoFactor?: boolean; accounts?: Partial<Account>[]; ornaments?: Partial<Ornament>[]; series?: string[] } = {}) {
  const state = {
    signedIn: options.signedIn ?? true,
    username: "mom",
    /** Signing in also needs the code 123456. */
    twoFactor: options.twoFactor ?? false,
    offline: false,
    /** The next change is made, but its answer never arrives. */
    losesNextAnswer: false,
    /** While set, changes wait for it. */
    hold: null as Promise<void> | null,
    /** The secret of the one link that works. */
    linkToken: null as string | null,
    /** Having any makes the signed-in person an admin. */
    accounts: (options.accounts ?? []).map((account, i): Account => ({
      id: `account-${i}`, username: "mom", isAdmin: false, hasPassword: true, hasTwoFactor: false, ornamentCount: 0, ...account,
    })),
    backups: { latest: null as BackupRun | null, lastSuccess: null as BackupRun | null, latestTest: null as BackupRun | null },
    /** Uploads fail with this message. */
    photoProblem: null as string | null,
    /** Returned once by the next change, instead of making it. */
    nextProblem: null as { status: number; body: object } | null,
    series: (options.series ?? []).map((name, i): Series => ({ id: `series-${i}`, name, ornamentCount: 1 })),
    ornaments: [] as Ornament[],
    searches: [] as Record<string, string>[],
    changes: [] as { method: string; path: string; body: any; headers: Record<string, string> }[],
  };
  state.ornaments = (options.ornaments ?? []).map((ornament, i) => ({
    id: `ornament-${i}`, name: "Unnamed", year: null, series: null, numberInSeries: null,
    isSpecialEdition: false, editionName: null, itemNumber: null, price: null, owner: null, notes: null, photoId: null, ...ornament,
  }));

  const toOrnament = (id: string, { seriesId, ...rest }: OrnamentInput): Ornament => ({
    id, ...rest, series: state.series.find((series) => series.id === seriesId) ?? null,
    photoId: state.ornaments.find((ornament) => ornament.id === id)?.photoId ?? null,
  });

  vi.stubGlobal("fetch", async (url: string, init: RequestInit) => {
    if (state.offline) throw new TypeError("Failed to fetch");
    const { pathname, searchParams: params } = new URL(url, "http://localhost");
    const path = pathname.replace("/api", "");
    const method = init.method!;
    const body = typeof init.body === "string" ? JSON.parse(init.body) : init.body;
    const empty = (status: number) => new Response(null, { status });

    if (path === "/auth/sign-in") {
      if (body.password !== "right password") {
        return Response.json({ detail: "The username or password is wrong." }, { status: 401 });
      }
      if (state.twoFactor) return Response.json({ needsCode: true });
      state.signedIn = true;
      return empty(204);
    }
    if (path === "/auth/sign-in/code") {
      if (body.code !== "123456") return Response.json({ detail: "That code did not work." }, { status: 401 });
      state.signedIn = true;
      return empty(204);
    }
    if (path === "/auth/password-link" || path === "/auth/set-password") {
      if (body.token !== state.linkToken) return Response.json({ detail: "This link has expired." }, { status: 410 });
      if (path === "/auth/password-link") return Response.json({ username: "mom" });
      if (body.password.length < 12) {
        return Response.json({ errors: { password: ["Use at least 12 characters."] } }, { status: 400 });
      }
      state.linkToken = null;
      if (state.twoFactor) return Response.json({ needsCode: true });
      state.signedIn = true;
      return empty(204);
    }
    if (!state.signedIn) return empty(401);
    if (path === "/auth/me") {
      return Response.json({ username: state.username, isAdmin: state.accounts.length > 0, hasTwoFactor: state.twoFactor });
    };

    if (method !== "GET") {
      state.changes.push({ method, path, body, headers: init.headers as Record<string, string> });
      if (state.hold) await state.hold;
      if (state.nextProblem) {
        const problem = state.nextProblem;
        state.nextProblem = null;
        return Response.json(problem.body, { status: problem.status });
      }
    }
    if (path === "/auth/sign-out") {
      state.signedIn = false;
      return empty(204);
    }

    if (path === "/auth/two-factor") return Response.json({ recoveryCodesLeft: 10 });
    if (path.startsWith("/auth/two-factor/")) {
      if (path.endsWith("/enable")) {
        if (body.code !== "123456") return Response.json({ errors: { code: ["That code did not work."] } }, { status: 400 });
        state.twoFactor = true;
        return Response.json({ codes: ["AAAAA-11111", "BBBBB-22222"] });
      }
      if (body.password !== "right password") {
        return Response.json({ errors: { password: ["That password is wrong."] } }, { status: 400 });
      }
      if (path.endsWith("/setup")) return Response.json({ secret: "ABCDEFGHIJKLMNOP", uri: "otpauth://totp/test?secret=ABCDEFGHIJKLMNOP" });
      if (path.endsWith("/recovery-codes")) return Response.json({ codes: ["CCCCC-33333"] });
      state.twoFactor = false;
      return empty(204);
    }

    if (path === "/users") {
      if (method === "GET") return Response.json(state.accounts);
      state.accounts.push({ id: `account-${state.accounts.length}`, username: body.username, isAdmin: false, hasPassword: false, hasTwoFactor: false, ornamentCount: 0 });
      return Response.json({ token: "new-user-token" });
    }
    if (path.startsWith("/users/")) {
      if (method === "DELETE") state.accounts = state.accounts.filter(({ id }) => path !== `/users/${id}`);
      return path.endsWith("/password-link") ? Response.json({ token: "reset-token" }) : empty(204);
    }

    if (path === "/backups" || path === "/backups/test") {
      if (method === "GET") return Response.json(state.backups);
      const isTest = path === "/backups/test";
      state.backups[isTest ? "latestTest" : "latest"] = { isTest, requestedAt: new Date().toISOString(), startedAt: null, finishedAt: null, succeeded: null, storedBytes: null, ornaments: null, photos: null, error: null };
      return empty(204);
    }

    if (path === "/series") {
      if (method === "GET") return Response.json(state.series);
      let found = state.series.find((series) => series.name.toLowerCase() === body.name.toLowerCase());
      if (!found) state.series.push((found = { id: `series-${state.series.length}`, name: body.name, ornamentCount: 0 }));
      return Response.json(found);
    }

    if (path === "/ornaments/owners") {
      return Response.json([...new Set(state.ornaments.flatMap(({ owner }) => owner ?? []))].sort());
    }
    if (path === "/ornaments/years") {
      return Response.json([...new Set(state.ornaments.flatMap(({ year }) => year ?? []))].sort((a, b) => b - a));
    }
    if (path === "/ornaments") {
      if (method === "GET") {
        state.searches.push(Object.fromEntries(params));
        const matches = state.ornaments.filter(
          ({ name, year, series, isSpecialEdition }) =>
            name.toLowerCase().includes(params.get("search")?.toLowerCase() ?? "") &&
            (!params.has("year") || year === Number(params.get("year"))) &&
            (!params.has("seriesId") || series?.id === params.get("seriesId")) &&
            (!params.has("oneOffsOnly") || !series) &&
            (!params.has("specialEditionsOnly") || isSpecialEdition),
        );
        const [page, pageSize] = [Number(params.get("page")), Number(params.get("pageSize"))];
        const items = matches.slice((page - 1) * pageSize, page * pageSize);
        return Response.json({ items, total: matches.length, page, pageSize });
      }
      const added = toOrnament(body.id, body);
      state.ornaments = [added, ...state.ornaments.filter(({ id }) => id !== added.id)];
      if (state.losesNextAnswer) {
        state.losesNextAnswer = false;
        throw new TypeError("Failed to fetch");
      }
      return Response.json(added, { status: 201 });
    }

    const index = state.ornaments.findIndex((ornament) => path.startsWith(`/ornaments/${ornament.id}`));
    if (index < 0) return empty(404);
    if (path.endsWith("/photo")) {
      if (state.photoProblem) return Response.json({ detail: state.photoProblem }, { status: 400 });
      state.ornaments[index]!.photoId = method === "PUT" ? `photo-of-${(body as File).name}` : null;
      return method === "PUT" ? Response.json(state.ornaments[index]) : empty(204);
    }
    if (method === "DELETE") {
      state.ornaments.splice(index, 1);
      return empty(204);
    }
    if (method === "PUT") state.ornaments[index] = toOrnament(state.ornaments[index]!.id, body);
    return Response.json(state.ornaments[index]);
  });

  return state;
}
