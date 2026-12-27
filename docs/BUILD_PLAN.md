# Ornament Keeper: Build Plan

Builds the MVP in the [spec](SPEC.md). Each step ends with something that works
and can be reviewed on its own. The API comes first, so the UI library can be
chosen before any real screens are built.

## 1. Skeleton

- ASP.NET Core API, React + Vite frontend, and PostgreSQL
- One app container that serves both the API and the built frontend
- EF Core migrations, a health check, and xUnit and Vitest set up
- GitHub Actions runs the build and tests on every pull request

**Done when:** one Docker Compose command starts the app, and a plain page shows
that it can reach the API and database.

## 2. Accounts

- ASP.NET Core Identity with a secure cookie: sign in, sign out, current user
- Lockout after repeated failed sign-ins, and protection against forged requests
- A command for Tyler to create an account or reset a password
- Each new account gets one collection

**Done when:** tests cover sign-in, lockout, and rejecting signed-out requests.

## 3. Ornaments and series API

- Add, view, edit, and delete ornaments; add and list series
- Search, filters, sorting, match count, and paging
- The field rules from the spec, including special editions

**Done when:** tests cover each rule, and show that one account cannot read or
change another's ornaments or series.

## 4. Choose the UI library

- Compare Mantine with two or three others
- Build the same small sample in each: the add form and a few collection cards
- Judge on an iPhone: ease of use, large text, accessibility, looks, and effort

**Done when:** Tyler picks one and the spec records it.

## 5. Sign-in and ornament screens

- Sign in and sign out
- Add and edit form, with "Add another" and series suggestions
- Ornament page, with a confirmation before deleting

**Done when:** an ornament can be added, edited, and deleted on an iPhone.

## 6. Collection page

- Grid with placeholders and special edition badges
- Search, filters, sorting, match count, and reset

**Done when:** it stays quick and easy to use on an iPhone with 1,000 sample
ornaments.

## 7. Photos

- Upload from the camera or photo library, with a size limit
- Convert to JPEG or WebP, resize, make a thumbnail, and remove location data
- Access checks on every photo, and cleanup when an ornament is deleted

**Done when:** a real HEIC photo from an iPhone uploads and displays, and tests
show that one account cannot open another's photos.

## 8. Launch for Mom

- Deploy to the VPS with a domain and HTTPS
- Nightly backups to a different machine, and one tested restore
- Load her note with a script, then check the total against it
- Run the demo from the spec

**Done when:** she adds an ornament on her own phone without help.

## Needed from Tyler

| Before step | What |
|---|---|
| 4 | Any UI libraries to include in the comparison |
| 7 | One original HEIC photo from an iPhone |
| 8 | The VPS, the domain, and a copy of Mom's note |

Seeing a few lines of the note before step 3 would be better still, because it
could change the ornament fields.
