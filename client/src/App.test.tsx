import { notifications } from "@mantine/notifications";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterAll, beforeEach, describe, expect, test } from "vitest";
import { App } from "./App";
import { fakeApi } from "./fake-api";
import { createQueryClient } from "./queries";
import { createAppRouter } from "./routes";

const user = userEvent.setup();

function open(path = "/") {
  window.history.replaceState(null, "", path);
  render(<App queryClient={createQueryClient()} router={createAppRouter()} />);
}

const field = (label: string | RegExp) => screen.findByRole("textbox", { name: label });
const press = async (name: string) => user.click(await screen.findByRole("button", { name }));
const heading = (name: string) => screen.findByRole("heading", { level: 1, name });

const dogHouse = { name: "Home Is Where the Dog Is", itemNumber: "1HGO3590" };
const frosty = {
  name: "Frosty Friends 2026", year: 2026, series: { id: "series-0", name: "Frosty Friends" }, numberInSeries: 47,
  isSpecialEdition: true, editionName: "Repaint",
};

beforeEach(() => notifications.clean());

describe("signing in", () => {
  test("shows the collection after the right password", async () => {
    fakeApi({ signedIn: false, ornaments: [dogHouse] });
    open();
    await user.type(await field("Username"), "mom");
    await user.type(screen.getByLabelText("Password"), "right password");
    await press("Sign in");
    expect(await screen.findByText(dogHouse.name)).toBeInTheDocument();
  });

  test("explains a wrong password and keeps the username", async () => {
    fakeApi({ signedIn: false });
    open();
    await user.type(await field("Username"), "mom");
    await user.type(screen.getByLabelText("Password"), "wrong password");
    await press("Sign in");
    expect(await screen.findByRole("alert")).toHaveTextContent("The username or password is wrong.");
    expect(await field("Username")).toHaveValue("mom");
    expect(screen.getByLabelText("Password")).toHaveValue("");
  });

  test("signing out hides the collection", async () => {
    fakeApi({ ornaments: [dogHouse] });
    open();
    await screen.findByText(dogHouse.name);
    await press("Sign out");
    expect(await screen.findByLabelText("Password")).toBeInTheDocument();
    expect(screen.queryByText(dogHouse.name)).not.toBeInTheDocument();
  });

  test("keeps what was typed when the session ends", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Lamplight Library");
    api.signedIn = false;
    await press("Save");

    const dialog = await screen.findByRole("dialog", { name: "Sign in again" });
    expect(within(dialog).getByRole("textbox", { name: "Username" })).toHaveValue("mom");
    await user.type(within(dialog).getByLabelText("Password"), "right password");
    await user.click(within(dialog).getByRole("button", { name: "Sign in" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(await field(/^Name/)).toHaveValue("Lamplight Library");
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments[0]).toMatchObject({ name: "Lamplight Library" });
  });
});

describe("other tabs", () => {
  const otherTab = new BroadcastChannel("session");
  afterAll(() => otherTab.close());

  test("signing out there hides the collection here", async () => {
    fakeApi({ ornaments: [dogHouse] });
    open();
    await screen.findByText(dogHouse.name);
    otherTab.postMessage("signed out");
    expect(await screen.findByLabelText("Password")).toBeInTheDocument();
    expect(screen.queryByText(dogHouse.name)).not.toBeInTheDocument();
  });

  test("someone else signing in there replaces the collection and anything typed here", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Half done");
    api.username = "aunt";
    otherTab.postMessage("signed in");
    await waitFor(async () => expect(await field(/^Name/)).toHaveValue(""));
  });

  test("the same person signing in there keeps what was typed here", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Half done");
    api.signedIn = false;
    await press("Save");
    await screen.findByRole("dialog", { name: "Sign in again" });
    api.signedIn = true;
    otherTab.postMessage("signed in");
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(await field(/^Name/)).toHaveValue("Half done");
  });
});

describe("adding", () => {
  test("needs only a name", async () => {
    const api = fakeApi();
    open();
    await user.click(await screen.findByRole("link", { name: "Add an ornament" }));
    await press("Save");
    expect(await screen.findByText("Enter a name.")).toBeInTheDocument();
    expect(await field(/^Name/)).toHaveFocus();
    expect(api.changes).toEqual([]);

    await user.type(await field(/^Name/), "Best Dog Ever");
    expect(screen.queryByText("Enter a name.")).not.toBeInTheDocument();
    await press("Save");
    await heading("My ornaments");
    expect(await screen.findByRole("link", { name: /Best Dog Ever/ })).toBeInTheDocument();
    expect(api.changes).toHaveLength(1);
    expect(api.changes[0]!.headers).toHaveProperty("X-Ornament-Keeper");
    expect(api.changes[0]!.body).toMatchObject({ year: null, seriesId: null, isSpecialEdition: false });
  });

  test("saves a special edition in an existing series, whatever the capitals", async () => {
    const api = fakeApi({ series: ["Frosty Friends"] });
    open("/add");
    await user.type(await field(/^Name/), "Frosty Friends 2026");
    await user.type(await field("Year"), "2026");
    expect(screen.queryByLabelText("Special edition")).not.toBeInTheDocument();

    await user.type(screen.getByRole("combobox", { name: "Series" }), "frosty friend");
    expect(screen.getByText("“frosty friend” will be a new series.")).toBeInTheDocument();
    await user.type(screen.getByRole("combobox", { name: "Series" }), "s");
    expect(screen.queryByText(/will be a new series/)).not.toBeInTheDocument();

    await user.type(await field("Number in series"), "47");
    await user.click(screen.getByLabelText("Special edition"));
    await user.type(await field("Edition name"), "Repaint");
    await press("Save");
    await heading("My ornaments");
    expect(api.series).toHaveLength(1);
    expect(api.ornaments[0]).toMatchObject(frosty);
  });

  test("offers a clean form for the next one", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "First");
    await user.type(await field("Year"), "2024");
    await press("Save and add another");
    await waitFor(() => expect(screen.getByLabelText("Year")).toHaveValue(""));
    const name = await field(/^Name/);
    expect(name).toHaveValue("");
    expect(name).toHaveFocus();
    await user.type(name, "Second");
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments.map((ornament) => ornament.name)).toEqual(["Second", "First"]);
  });

  test("checks the year and the number", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Typo");
    await user.type(await field("Year"), "202");
    await user.type(screen.getByRole("combobox", { name: "Series" }), "New Series");
    await user.type(await field("Number in series"), "0");
    await press("Save");
    expect(await screen.findByText("Enter a four-digit year.")).toBeInTheDocument();
    expect(screen.getByText("Enter a number of 1 or more.")).toBeInTheDocument();
    expect(api.changes).toEqual([]);
  });

  test("shows a problem found by the API next to its field", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Too much");
    api.nextProblem = { status: 400, body: { errors: { itemNumber: ["Use 50 characters or fewer."] } } };
    await press("Save");
    expect(await screen.findByText("Use 50 characters or fewer.")).toBeInTheDocument();
    expect(await field("Item number")).toHaveFocus();
  });

  test("keeps what was typed when the connection fails", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Offline");
    api.offline = true;
    await press("Save");
    expect(await screen.findByRole("alert")).toHaveTextContent("Check your connection");
    api.offline = false;
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments).toHaveLength(1);
  });

  test("does not add a second one when the answer to the first try is lost", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Santa");
    api.losesNextAnswer = true;
    await press("Save");
    expect(await screen.findByRole("alert")).toHaveTextContent("Check your connection");
    await user.type(await field(/^Name/), " again");
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments.map(({ name }) => name)).toEqual(["Santa again"]);
  });

  test("ignores changes while saving, since they would be lost", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Santa");
    let release = () => {};
    api.hold = new Promise((resolve) => (release = resolve));
    await press("Save");
    await waitFor(() => expect(api.changes).toHaveLength(1));
    await user.type(await field(/^Name/), " and more");
    expect(await field(/^Name/)).toHaveValue("Santa");
    expect(screen.getByRole("button", { name: "Add a photo" })).toBeDisabled();
    release();
    await heading("My ornaments");
    expect(api.ornaments[0]!.name).toBe("Santa");
  });

  test("moves to the message when saving before another one fails", async () => {
    const api = fakeApi();
    open("/add");
    await user.type(await field(/^Name/), "Rocking Horse");
    api.offline = true;
    await press("Save and add another");
    const message = await screen.findByRole("alert");
    expect(message.parentElement).toHaveFocus();
    expect(await field(/^Name/)).toHaveValue("Rocking Horse");
  });

  test("asks before leaving with unsaved changes", async () => {
    fakeApi();
    open();
    await user.click(await screen.findByRole("link", { name: "Add an ornament" }));
    await user.type(await field(/^Name/), "Half done");
    await press("‹ Back");
    await press("Keep editing");
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(await field(/^Name/)).toHaveValue("Half done");
    await press("‹ Back");
    await press("Leave without saving");
    await heading("My ornaments");
  });
});

describe("one-time links", () => {
  test("let someone choose a password and go straight in", async () => {
    const api = fakeApi({ signedIn: false, ornaments: [dogHouse] });
    api.linkToken = "secret";
    open("/set-password#secret");
    expect(await field("Username")).toHaveValue("mom");
    await user.type(screen.getByLabelText("New password"), "short");
    await press("Save and sign in");
    expect(await screen.findByText("Use at least 12 characters.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("New password"), " but longer now");
    await press("Save and sign in");
    expect(await screen.findByText(dogHouse.name)).toBeInTheDocument();
    expect(window.location.href).not.toContain("secret");
  });

  test("explain when they no longer work", async () => {
    fakeApi({ signedIn: false });
    open("/set-password#old");
    expect(await screen.findByRole("alert")).toHaveTextContent("This link has expired.");
    expect(screen.queryByLabelText("New password")).not.toBeInTheDocument();
    await press("Go to Ornament Keeper");
    expect(await screen.findByLabelText("Password")).toBeInTheDocument();
  });
});

describe("managing users", () => {
  const me = { isAdmin: true, ornamentCount: 1 };
  const aunt = { username: "aunt", ornamentCount: 214 };
  const card = (name: string) => screen.findByRole("listitem", { name });

  test("is only offered to admins", async () => {
    fakeApi();
    open();
    await screen.findByRole("button", { name: "Sign out" });
    expect(screen.queryByRole("link", { name: "Users" })).not.toBeInTheDocument();
  });

  test("shows nothing to others who open the page", async () => {
    fakeApi();
    open("/users");
    expect(await screen.findByRole("heading", { level: 1 })).not.toHaveTextContent("Users");
  });

  test("adds a user, and explains mistakes next to the field", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    open();
    await user.click(await screen.findByRole("link", { name: "Users" }));
    await press("Add a user");
    await user.type(await field("Username"), "au");
    api.nextProblem = { status: 400, body: { errors: { username: ["Use 3 to 30 letters."] } } };
    await press("Add user");
    expect(await screen.findByText("Use 3 to 30 letters.")).toBeInTheDocument();

    await user.type(await field("Username"), "nt");
    await press("Add user");
    expect(await field("Link")).toHaveValue("http://localhost:3000/set-password#new-user-token");
    await press("Done");
    expect(await card("aunt")).toHaveTextContent("No password yet");
    expect(api.changes.at(-1)!.body).toEqual({ username: "aunt" });
  });

  test("names the added user on the link, whatever is typed meanwhile", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    open("/users");
    await press("Add a user");
    await user.type(await field("Username"), "aunt");
    let release = () => {};
    api.hold = new Promise((resolve) => (release = resolve));
    await press("Add user");
    await user.type(await field("Username"), "ie");
    release();
    expect(await screen.findByText(/Send this link to aunt only/)).toBeInTheDocument();
  });

  test("makes a link for a forgotten password only after confirming", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me, aunt] });
    open("/users");
    await user.click(within(await card(aunt.username)).getByRole("button", { name: "Reset password" }));
    expect(await screen.findByText(/Their current password works until they do/)).toBeInTheDocument();
    expect(api.changes).toEqual([]);
    await press("Make a link");
    expect(await field("Link")).toHaveValue("http://localhost:3000/set-password#reset-token");
    expect(api.changes).toMatchObject([{ method: "POST", path: "/users/account-1/password-link" }]);
  });

  test("lets admins change their own password", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me, aunt] });
    api.linkToken = "reset-token";
    open("/users");
    await press("Change password");
    await press("Continue");
    await user.type(await screen.findByLabelText("New password"), "wooden sleigh bells");
    await press("Save and sign in");
    await user.type(await screen.findByLabelText("Code", { selector: "input" }), "123456");
    await press("Sign in");
    await heading("My ornaments");
  });

  test("removes someone else only after confirming", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me, aunt] });
    open("/users");
    expect(within(await card("mom")).queryByRole("button", { name: "Remove" })).not.toBeInTheDocument();
    await user.click(within(await card(aunt.username)).getByRole("button", { name: "Remove" }));
    const dialog = await screen.findByRole("dialog", { name: "Remove this user?" });
    expect(dialog).toHaveTextContent("All 214 of their ornaments and photos will be deleted too.");
    expect(api.changes).toEqual([]);
    await user.click(within(dialog).getByRole("button", { name: "Remove" }));
    await waitFor(() => expect(screen.queryByRole("listitem", { name: aunt.username })).not.toBeInTheDocument());
    expect(api.accounts).toHaveLength(1);
  });
});

describe("backups", () => {
  const me = { isAdmin: true };
  const run = { isTest: false, ornaments: null, photos: null, requestedAt: new Date().toISOString(), startedAt: new Date().toISOString(), finishedAt: new Date().toISOString(), succeeded: true, storedBytes: 42_000_000, error: null };
  const restoreTest = { ...run, isTest: true, storedBytes: null, ornaments: 120, photos: 45 };

  test("can be asked for by admins, from the users page", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    open("/users");
    await user.click(await screen.findByRole("link", { name: "Backups" }));
    expect(await screen.findByText("None yet")).toBeInTheDocument();
    await press("Back up now");
    expect(await screen.findByText("Waiting for the server to start.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Back up now" })).toBeDisabled();
    expect(api.changes.map(({ method, path }) => [method, path])).toEqual([["POST", "/backups"]]);
  });

  test("show why the last one failed, and when one last worked", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    api.backups = { latest: { ...run, succeeded: false, error: "Fatal: access denied" }, lastSuccess: run, latestTest: null };
    open("/backups");
    expect(await screen.findByRole("alert")).toHaveTextContent("Fatal: access denied");
    expect(screen.getByText("42 MB of backup storage used")).toBeInTheDocument();
  });

  test("warn when the server does not pick up a request", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    const requestedAt = new Date(Date.now() - 10 * 60 * 1000).toISOString();
    api.backups.latest = { ...run, requestedAt, startedAt: null, finishedAt: null, succeeded: null };
    open("/backups");
    expect(await screen.findByRole("alert")).toHaveTextContent("The server has not started");
  });

  test("can be tested for restoring, once there is one", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    api.backups = { latest: run, lastSuccess: run, latestTest: null };
    open("/backups");
    await screen.findByText("Last restore test");
    await press("Test restore");
    expect(await screen.findByText("Waiting for the server to start.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Back up now" })).toBeDisabled();
    expect(api.changes.map(({ method, path }) => [method, path])).toEqual([["POST", "/backups/test"]]);
  });

  test("show what a restore test found", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [me] });
    api.backups = { latest: run, lastSuccess: run, latestTest: restoreTest };
    open("/backups");
    expect(await screen.findByText("Found 120 ornaments and 45 photos")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  test("are not shown to others", async () => {
    fakeApi();
    open("/backups");
    expect(await screen.findByRole("heading", { level: 1 })).not.toHaveTextContent("Backups");
  });
});

describe("photos", () => {
  const photo = (size = 10) => new File([new Uint8Array(size)], "santa.heic", { type: "image/heic" });
  const choose = async (file: File) => {
    await screen.findByRole("group", { name: "Photo" });
    await user.upload(document.querySelector<HTMLInputElement>("input[type=file]")!, file);
  };

  test("are added with a new ornament, and shown", async () => {
    const api = fakeApi();
    open("/add");
    await choose(photo());
    expect(await screen.findByRole("img", { name: "Chosen photo" })).toHaveAttribute("src", "blob:preview");
    await user.type(await field(/^Name/), "Santa");
    await press("Save and add another");
    await waitFor(() => expect(screen.queryByRole("img", { name: "Chosen photo" })).not.toBeInTheDocument());
    await user.type(await field(/^Name/), "No photo");
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments.map(({ name, photoId }) => [name, photoId])).toEqual([
      ["No photo", null], ["Santa", "photo-of-santa.heic"],
    ]);
    await user.click(await screen.findByRole("link", { name: /Santa/ }));
    expect(await screen.findByRole("img", { name: "Photo of Santa" }))
      .toHaveAttribute("src", "/api/photos/photo-of-santa.heic/full");
  });

  test("that fail can be tried again without adding the ornament twice", async () => {
    const api = fakeApi();
    api.photoProblem = "This file could not be read as a photo.";
    open("/add");
    await choose(photo());
    await user.type(await field(/^Name/), "Santa");
    await press("Save");
    expect(await screen.findByRole("alert"))
      .toHaveTextContent("Everything except the photo is saved. This file could not be read as a photo.");
    api.photoProblem = null;
    await press("Save");
    await heading("My ornaments");
    expect(api.ornaments).toHaveLength(1);
    expect(api.ornaments[0]).toMatchObject({ name: "Santa", photoId: "photo-of-santa.heic" });
  });

  test("can be removed", async () => {
    const api = fakeApi({ ornaments: [{ ...dogHouse, photoId: "old" }] });
    open("/ornaments/ornament-0/edit");
    await press("Remove photo");
    expect(api.changes).toEqual([]);
    await press("Save");
    await heading(dogHouse.name);
    expect(api.ornaments[0]!.photoId).toBeNull();
    expect(screen.queryByRole("img", { name: /Photo of/ })).not.toBeInTheDocument();
  });

  test("over the size limit are refused before uploading", async () => {
    fakeApi();
    open("/add");
    await choose(photo(25 * 1024 * 1024 + 1));
    expect(await screen.findByRole("alert")).toHaveTextContent("This photo is too large.");
    expect(screen.getByRole("button", { name: "Add a photo" })).toBeInTheDocument();
  });
});

describe("the collection", () => {
  const series = ["Frosty Friends"];
  const standard = { ...frosty, name: "Frosty Friends 2025", year: 2025, isSpecialEdition: false, editionName: null };
  const ornaments = [frosty, standard, dogHouse];
  const cards = () => screen.queryAllByRole("listitem").map((card) => within(card).getByRole("link").textContent);
  const showsOnly = (...names: string[]) =>
    waitFor(() => {
      expect(cards()).toHaveLength(names.length);
      names.forEach((name, i) => expect(cards()[i]).toContain(name));
    });
  const choose = async (label: string, option: string) =>
    user.selectOptions(await screen.findByRole("combobox", { name: label }), option);
  const toggle = (name: string) => screen.findByRole("checkbox", { name });

  test("filters combine, and reset together", async () => {
    fakeApi({ ornaments, series });
    open();
    await showsOnly("Frosty Friends 2026", "Frosty Friends 2025", "Home Is Where the Dog Is");
    expect(screen.getByText("3 ornaments")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Reset filters" })).not.toBeInTheDocument();

    await choose("Series", "Frosty Friends");
    await showsOnly("Frosty Friends 2026", "Frosty Friends 2025");
    await choose("Year", "2025");
    await showsOnly("Frosty Friends 2025");
    expect(screen.getByText("1 ornament matches")).toBeInTheDocument();
    await user.click(await toggle("Special editions"));
    expect(await screen.findByText("No ornaments match")).toBeInTheDocument();

    await choose("Sort by", "Name, A to Z");
    await press("Reset filters");
    expect(await screen.findByText("3 ornaments")).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: "Year" })).toHaveValue("");
    expect(screen.getByRole("combobox", { name: "Sort by" })).toHaveValue("name");
  });

  test("one-offs switches off the filters that never apply to them", async () => {
    fakeApi({ ornaments, series });
    open("/?seriesId=series-0&specialEditionsOnly=true");
    await showsOnly("Frosty Friends 2026");
    await user.click(await toggle("One-offs"));
    await showsOnly("Home Is Where the Dog Is");
    expect(await toggle("Special editions")).not.toBeChecked();
    expect(screen.getByRole("combobox", { name: "Series" })).toHaveValue("");
    await user.click(await toggle("Special editions"));
    await showsOnly("Frosty Friends 2026");
    expect(await toggle("One-offs")).not.toBeChecked();
  });

  test("searches once typing pauses, and keeps the search after viewing an ornament", async () => {
    const api = fakeApi({ ornaments, series });
    open();
    await user.type(await field("Search"), "dog");
    await showsOnly("Home Is Where the Dog Is");
    expect(api.searches.map(({ search }) => search)).toEqual([undefined, "dog"]);

    await user.click(screen.getByRole("link", { name: /Dog Is/ }));
    await heading("Home Is Where the Dog Is");
    await press("‹ Back");
    expect(await field("Search")).toHaveValue("dog");
    await showsOnly("Home Is Where the Dog Is");
    await press("Clear search");
    expect(await screen.findByText("3 ornaments")).toBeInTheDocument();
  });

  test("keeps the filters after deleting an ornament", async () => {
    fakeApi({ ornaments, series });
    open("/?seriesId=series-0");
    await user.click(await screen.findByRole("link", { name: /Frosty Friends 2026/ }));
    await press("Delete");
    const dialog = await screen.findByRole("dialog", { name: "Delete this ornament?" });
    await user.click(within(dialog).getByRole("button", { name: "Delete" }));
    await heading("My ornaments");
    await showsOnly("Frosty Friends 2025");
  });

  test("loads the rest while scrolling", async () => {
    const api = fakeApi({ ornaments: Array.from({ length: 200 }, (_, i) => ({ name: `Ornament ${i}` })) });
    open();
    expect(await screen.findByText("200 ornaments")).toBeInTheDocument();
    expect(await screen.findByText("Ornament 199")).toBeInTheDocument();
    expect(screen.getAllByText(/^Ornament \d+$/)).toHaveLength(200);
    expect(api.searches.map(({ page }) => page)).toEqual(["1", "2", "3"]);
  });

  test("can try again when the connection fails", async () => {
    const api = fakeApi({ ornaments, series });
    open("/?year=1999");
    await screen.findByText("No ornaments match");
    api.offline = true;
    await press("Reset filters");
    const retry = await screen.findByRole("button", { name: "Try again" }, { timeout: 6000 });
    api.offline = false;
    await user.click(retry);
    await showsOnly("Frosty Friends 2026", "Frosty Friends 2025", "Home Is Where the Dog Is");
  }, 10_000);
});

describe("an ornament", () => {
  test("shows its details", async () => {
    fakeApi({ ornaments: [frosty] });
    open();
    await user.click(await screen.findByRole("link", { name: /Frosty Friends 2026/ }));
    await heading("Frosty Friends 2026");
    expect(screen.getByText("Repaint")).toBeInTheDocument();
    expect(screen.getByText("47")).toBeInTheDocument();
    expect(screen.queryByText("Item number")).not.toBeInTheDocument();
  });

  test("can become a one-off, which clears the series fields", async () => {
    const api = fakeApi({ ornaments: [frosty], series: ["Frosty Friends"] });
    open("/ornaments/ornament-0/edit");
    expect(await field("Edition name")).toHaveValue("Repaint");
    await user.clear(screen.getByRole("combobox", { name: "Series" }));
    await press("Save");
    await heading("Frosty Friends 2026");
    expect(api.changes).toHaveLength(1);
    expect(api.changes[0]!.body).toMatchObject({
      name: "Frosty Friends 2026", year: 2026, seriesId: null, numberInSeries: null,
      isSpecialEdition: false, editionName: null,
    });
  });

  test("goes back to the collection after editing it straight from a link", async () => {
    fakeApi({ ornaments: [dogHouse] });
    open("/ornaments/ornament-0/edit");
    await user.type(await field(/^Name/), "!");
    await press("Save");
    await heading(`${dogHouse.name}!`);
    await press("‹ Back");
    await heading("My ornaments");
  });

  test("cannot be edited from an old copy when the latest one does not load", async () => {
    const api = fakeApi({ ornaments: [dogHouse] });
    open("/ornaments/ornament-0");
    await heading(dogHouse.name);
    api.offline = true;
    await user.click(screen.getByRole("link", { name: "Edit" }));
    const retry = await screen.findByRole("button", { name: "Try again" }, { timeout: 6000 });
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    api.offline = false;
    api.ornaments[0]!.name = "Renamed elsewhere";
    await user.click(retry);
    expect(await field(/^Name/)).toHaveValue("Renamed elsewhere");
  }, 10_000);

  test("is deleted only after confirming", async () => {
    const api = fakeApi({ ornaments: [dogHouse] });
    open("/ornaments/ornament-0");
    await press("Delete");
    await press("Keep it");
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(api.ornaments).toHaveLength(1);

    await press("Delete");
    const dialog = await screen.findByRole("dialog", { name: "Delete this ornament?" });
    await user.click(within(dialog).getByRole("button", { name: "Delete" }));
    await heading("My ornaments");
    expect(api.ornaments).toEqual([]);
    expect(await screen.findByText(/Your collection is empty/)).toBeInTheDocument();
  });

  test("that is missing says so", async () => {
    fakeApi();
    open("/ornaments/gone");
    await heading("Not found");
  });
});

describe("two-step sign-in", () => {
  const type = async (label: string | RegExp, text: string) =>
    user.type(await screen.findByLabelText(label, { selector: "input" }), text);

  test("asks for a code after the password", async () => {
    fakeApi({ signedIn: false, twoFactor: true });
    open();
    await type("Username", "mom");
    await type("Password", "right password");
    await press("Sign in");

    await type("Code", "000000");
    await press("Sign in");
    expect(await screen.findByRole("alert")).toHaveTextContent("That code did not work.");

    await type("Code", "123456");
    await press("Sign in");
    await heading("My ornaments");
  });

  test("asks for a code after choosing a password through a link", async () => {
    const api = fakeApi({ signedIn: false, twoFactor: true });
    api.linkToken = "secret";
    open("/set-password#secret");
    await type("New password", "a long new password");
    await press("Save and sign in");

    await type("Code", "123456");
    await press("Sign in");
    await heading("My ornaments");
  });

  test("is turned on with a password and a code, and shows recovery codes", async () => {
    fakeApi();
    open("/security");
    await press("Turn on");
    await type("Password", "right password");
    await press("Continue");

    expect(await screen.findByRole("img", { name: /QR code/ })).toBeInTheDocument();
    expect(screen.getByText("ABCD EFGH IJKL MNOP")).toBeInTheDocument();
    await type("Code from the app", "123456");
    await press("Turn on");

    expect(await screen.findByText(/AAAAA-11111/)).toBeInTheDocument();
    await press("I have saved them");
    expect(await screen.findByText(/^On\./)).toBeInTheDocument();
  });

  test("is turned off with the password", async () => {
    fakeApi({ twoFactor: true });
    open("/security");
    await press("Turn off");
    await type("Password", "right password");
    await press("Turn off");

    expect(await screen.findByText(/^Off\./)).toBeInTheDocument();
  });

  test("is needed before an admin can manage users", async () => {
    fakeApi({ accounts: [{ isAdmin: true }] });
    open("/users");

    expect(await screen.findByRole("link", { name: "Set it up" })).toHaveAttribute("href", "/security");
    expect(screen.queryByRole("button", { name: "Add a user" })).not.toBeInTheDocument();
  });

  test("can be turned off by an admin for someone else", async () => {
    const api = fakeApi({ twoFactor: true, accounts: [{ isAdmin: true }, { username: "aunt", hasTwoFactor: true }] });
    open("/users");
    await press("Turn off two-step sign-in");
    await press("Turn off");

    await waitFor(() => expect(api.changes.at(-1)).toMatchObject({ method: "DELETE", path: "/users/account-1/two-factor" }));
  });
});
