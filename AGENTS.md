# LinkShelf repository instructions

## Release publishing

- Before publishing, update both application project versions together. Window titles read their assembly versions; do not hard-code them.
- `RELEASE_NOTES.md` must contain **only the version being released**. Replace its contents for each new release; never prepend or append older release notes. GitHub Actions uses the entire file as the Release body.
- Preserve the full chronological release history in `CHANGELOG.md` instead. Do not remove historical changelog entries.
- Before committing `Release LinkShelf vX.Y.Z`, verify that `RELEASE_NOTES.md` has a single current-version heading and no historical release sections, and that the ZIP name and documentation match the release version.
- Do not create a new release or replace any published tag or asset for documentation-only housekeeping. Verify CI and release assets before reporting a release as published.
