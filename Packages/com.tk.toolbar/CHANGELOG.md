# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.1] - 2026-12-10

### Fixed

- **Leaving Play mode no longer saves the project.** The play-mode reset dirtied the `ToolbarSettings`
  asset and called `AssetDatabase.SaveAssets()`, which writes every unsaved asset in the project, on
  each exit from Play mode. It now only restores `Time.timeScale` and the slider to the default.
- **Moving the slider no longer changes the settings asset.** The slider's value was written to
  `ToolbarSettings.lastKnownTimeScale` and marked the shared asset dirty, so the next save put each
  developer's last drag into version control. The slider now shows the real `Time.timeScale`, which
  the editor keeps across domain reloads (such as entering Play mode), and nothing is stored in the
  asset.

### Changed

- `ToolbarSettings.lastKnownTimeScale` is no longer written or read; it stays so existing assets and
  scripts that name it keep compiling.

### Added

- EditMode tests (`Tests/Editor`), the package's first. They use their own in-memory settings through
  an internal seam, so a project's own `ToolbarSettings` is never read or touched, and create and
  delete a temporary `Assets/TKToolbarTestTemp` folder holding one unrelated asset.

## [0.1.0] - 2026-07-03

### Added

- Time Scale slider with reset button on the main editor toolbar, backed by a `ToolbarSettings` asset (`Assets > Create > TK > Toolbar Settings`).
- Automatic `Time.timeScale` reset to the configured default on exiting Play mode.
- Configurable scene-switch buttons: replaces hardcoded build-index scene buttons with a `ToolbarSettings.scenes` list, one toolbar button per configured scene.
- Package README and this changelog.
