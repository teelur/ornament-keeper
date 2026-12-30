# Ornament Keeper: Feature Spec

Status: draft, updated 2026-12-27. Items marked **(proposed)** need confirming.

## Purpose

Give one collector (Mom) a better home for her Hallmark ornament collection
than the iPhone note she uses today.

The MVP is a proof of concept. It succeeds if she moves off the note and keeps
using the site.

## Users

- **Collector:** Mom, the main user. She keeps her list on an iPhone, so the
  phone experience comes first.
- **Helper:** Tyler, who sets up accounts and helps move the note over.

## MVP

### 1. Secure login

- Sign in with a username and password, and stay signed in on her own phone.
- Sign out.
- No public sign-up. Tyler has an admin account with a Users page, for adding
  accounts, helping with forgotten passwords, and removing accounts with their
  collections.
- People choose their own password through a one-time link, which Tyler sends
  them. It works for 7 days, and a new link cancels the old one. No email
  service is needed yet, and one could send the same links later.
- Admins see how many ornaments someone has, but not which ones. The first admin
  is created with a command, and other accounts made on the page are not admins.
- Passwords have at least 12 characters, with no rules about symbols, and are
  hashed by ASP.NET Core Identity.
- Five failed sign-ins in a row lock the account for 15 minutes. Wrong codes
  count too.
- One address gets 30 tries at signing in every 5 minutes, across all
  accounts.
- Two-step sign-in is optional, using a code from an authenticator app, with ten
  one-time recovery codes. Admins must turn it on to use the admin pages. A
  password link does not skip the code, and an admin can turn it off for someone
  who lost both their app and their codes.
- The site is served only over HTTPS.
- Every ornament belongs to a collection, and each account has one collection.
  The API returns only ornaments and photos from the signed-in user's collection.

### 2. Add ornaments

- A short form that needs only a name. See "Ornament fields".
- After saving, offer "Add another", since she will enter many in a row.
- Edit an ornament to fix mistakes.
- Delete an ornament, after a confirmation.

### 3. Collection page with filters

- Photo grid showing name, year, and a special edition badge, with a placeholder when there is no photo.
- Search by name, series, or item number. Every word has to match, in any order.
- Filter by year, by series, by one-offs only, and by special editions only.
  Filters can be combined.
- Sort by name, year, or recently added.
- Show how many ornaments match, and a clear way to reset the filters.

## Ornament fields

An ornament is either a one-off or part of a series. A series normally has one
standard release each year, plus one or more special editions.

Only the name is required, so an incomplete line in her note can still be
entered. **(proposed)**

### Ornament

| Field | Type | Required | Notes |
|---|---|---|---|
| name | text | yes | "Home Is Where the Dog Is" |
| year | number | no | Release year. Hallmark does not always list one for one-offs |
| series | link to Series | no | Empty means a one-off |
| number in series | number | no | Only shown with a series, such as 47 |
| special edition | yes / no, default no | yes | Only shown with a series |
| edition name | text | no | Only shown for special editions, such as "Repaint" |
| item number | text | no | Hallmark's code, such as 1HGO3590 |
| photo | one image | no | Her own photo |
| notes | text | no | Anything else from the iPhone note |

The system also records the collection, the date added, and the date last changed.

### Series

| Field | Type | Required | Notes |
|---|---|---|---|
| name | text | yes | "Frosty Friends". Unique within a collection |

The form suggests series she already has and lets her add a new one. Keeping
series as its own record stops spelling differences from splitting a filter,
and leaves room to show missing years later.

### Rules

- Several ornaments may share a series and year, because of special editions.
- A special edition may share its number with the standard release or have none,
  so the number is never required or forced to be unique.
- The app may suggest a year or number, but never blocks an unusual one. A year
  only needs four digits, and a number has to be 1 or more.
- Numbers and special editions need a series, and an edition name needs a special
  edition.
- Adding a series that already exists, even with different capital letters, uses
  the existing one.

### Examples from hallmark.com

| Field | One-off | Series |
|---|---|---|
| name | Home Is Where the Dog Is | Frosty Friends 2026 |
| year | not listed | 2026 |
| series | none | Frosty Friends |
| number in series | none | 47 |
| item number | 1HGO3590 | 5QXR8002 |

Hallmark also lists artist, material, dimensions, retail price, a description,
and whether a gift box is included. The MVP leaves these out: she would have to
type them, and none is needed to identify or filter an ornament. Artist is the
first one to add if she cares about it.

iPhones often save photos as HEIC, which many browsers cannot display. Uploads
can be HEIC, JPEG, PNG, WebP or AVIF, up to 25 MB. The app turns them upright,
converts them to WebP in two sizes (2048 and 640 pixels on the longest side),
and removes the location and other hidden details. The original is not kept.

## Moving from the iPhone note

Retyping the whole list could stop her from switching, so Tyler loads the note
for her once, using a script. An import screen is not part of the MVP.
**(proposed)**

1. Get a copy of the note.
2. Compare it with the fields above, and adjust them if she records something
   that is missing.
3. Load the list into her account, keeping any unclear text in notes.
4. Check the total against the note. She keeps the note until she is happy.

## Demo

1. Open the site on her iPhone, with her own list already loaded and photos on
   some of the ornaments.
2. Find one of her ornaments using search and the filters.
3. Have her add an ornament herself, including the photo.

**Success:** she adds one without help, and later adds more without being asked.

## After the MVP

- Storage boxes and locations
- Quantity, condition, original box, purchase date, and price paid
- Wishlist and series completion ("which ones am I missing?")
- Estimated values and insurance export
- Barcode scanning or photo recognition
- A full Hallmark catalog (needs a data source and a rights check)
- Self-service sign-up and password reset by email
- Billing and plans
- Sharing a collection

## Screens

1. **Sign in**
2. **Collection:** grid, search, filters, and an Add button
3. **Ornament:** larger photo and details, with edit and delete
4. **Add / edit:** one short form

## Design principles

- Large text and tap targets, with plain-language labels
- Adding an ornament should feel as quick as adding a line to a note
- Nothing is lost by accident

## Visual design

Modern but cozy: warm cream surfaces, pine green, rounded corners, and soft
shadows. Tyler chose this design, called Evergreen, from three samples.

| Part | Choice |
|---|---|
| Logo | An ornament in its keepsake box. The files are in `client/src/assets/logo` |
| Font | Figtree, bundled with the app. Headings use weight 700 |
| Base text size | 18px |
| Page background | `#f6f2e9` |
| Cards and fields | `#fffdf8`, with `#a49c8c` field borders |
| Text | `#2b2a26`, or `#625d52` for secondary text |
| Placeholder text | `#736d61` |
| Errors | `#a92b25`, for the message and the field border |
| Unselected filters | `#e9e2d3` |
| Photo placeholder | Gradient from `#dfe9dc` to `#b9cfb8` |
| Corners and control size | Mantine's `lg` radius and `md` size |

The main color is shade 7 of this Mantine palette:

```ts
pine: ["#eef5ef", "#dceade", "#b9d4bd", "#93bd9a", "#73a97c", "#5f9c69", "#4a8656", "#2c5e3b", "#234d30", "#183a23"]
```

- The collection is a grid of cards, two across on a phone and three on wider
  screens. Each card has the photo on top, then name, year and series, and a
  light green badge for special editions.
- Filters are a row of rounded chips that scrolls sideways.
- The search field stays at the top while scrolling, and more ornaments load
  before the end is reached.
- The newest additions come first, unless she picks another order. Filters, order,
  and scroll position are kept when she opens an ornament and comes back.
- One-offs have no series or special editions, so choosing one switches the other off.
- "Add an ornament" is a large rounded button that stays at the bottom of the
  screen.
- The add form fills the screen on a phone.
- After saving, a short message confirms it. Typing in a field clears its error.
- Mantine's default error, secondary, and placeholder colors are too faint on
  cream, so use the ones above.

## Tech stack

Settled. Based on Budget Board, so most of it is already familiar. See the [build plan](BUILD_PLAN.md) for the order of work.

| Part | Choice | Why |
|---|---|---|
| Frontend | React 19, TypeScript, Vite | Same as Budget Board |
| UI library | Mantine 9 | Familiar from Budget Board, and took the least code of the five options tried |
| Data loading | TanStack Query | Same as Budget Board |
| API | ASP.NET Core on .NET 11 | Same as Budget Board |
| Database | PostgreSQL with EF Core | Same as Budget Board |
| Sign-in | ASP.NET Core Identity with a secure cookie | No outside service or tokens to manage in the browser |
| Photo processing | Magick.NET | Reads HEIC; converts and resizes uploads |
| Photo storage | Files on a disk volume, behind a small storage interface | Simple now; can move to object storage later |
| Tests | xUnit for the API, Vitest for the frontend | xUnit is already used in Budget Board |
| Packaging | Docker Compose: one app container and PostgreSQL | The API also serves the built frontend, so there is one address and no CORS setup |

## Hosting

A rented VPS, chosen and set up by Tyler. The app needs from it:

- Docker Compose, a domain, and HTTPS through a reverse proxy.
- Only the reverse proxy is public. The database port is never published.
- The reverse proxy must allow uploads of at least 25 MB.
- Nightly backups of the database and photos together, to a different machine.
  Photos are in their own Docker volume, `photos`.
- Admins can see how backups are going, and ask for one or a restore test, in the app. The server
  runs them, so the app never holds the storage keys and cannot restore.
- One tested restore before she relies on the site instead of the note.

## Leaving room for a public product

This may become a paid service for other collectors. The MVP is still built for
one person, but these choices are cheap now and costly to change later:

- **Collections, not users, own the data.** Sharing a collection with family
  later will not need a data migration.
- **Accounts are kept apart from day one.** Automated tests check that one
  account cannot read or change another's ornaments, series, or photos.
- **IDs are random (UUIDs).** Links reveal nothing about other records.
- **Photos go through a storage interface.** Photo requests are checked for
  access, and files are never served from a public folder.
- **Nothing depends on an email address.** Accounts are identified by a random ID,
  and people sign in with a username. Email is an optional field that is not used
  yet. Usernames cannot contain an @, so signing in with either could be added
  later without mixing them up.
- **People set their own passwords.** Public sign-up and password reset by email
  can use the same one-time links.
- **Nothing is hard-coded for Mom.** Settings come from configuration.

Not built until there is demand: public sign-up, email, billing, plans, and
scaling beyond one server.

Before her friends join: a 30-day grace period when removing someone.

Settle before opening it to the public:

- **Accounts.** Confirmed email addresses, limits on repeated sign-up and sign-in
  attempts, and a record of what admins do.
- **License.** The repo is AGPL-3.0, so others may run and sell their own copies
  if they share their source. Decide on this before accepting outside code,
  since changing the license later would need each contributor's agreement.
- **Hallmark's rights.** Get legal advice before using their names in marketing,
  or their photos, descriptions, or catalog data in the product.
- **Obligations to customers.** Privacy policy, terms, data export, and account
  deletion.

## Open questions

1. Does the iPhone note record anything that has no field here?
2. Roughly how many ornaments are in it?
3. Is it only Hallmark, or other brands too?
4. How does she describe special editions, and does she own any one-offs that
   come in special editions?
