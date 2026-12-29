# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

## [3.1.0] - 2026-12-30

### Added

- Support Sliced, Filled and Tiled on the bound standard Image. Use the generated mesh for nine-slice borders, fill geometry, repeat UVs and partial tiles.
- Follow animated fill properties in real-time mode and recognize valid empty fills and borderless tiles with the center disabled.
- Combine standard Images in an opt-in target list. Include subtrees, exclude individual branches and inspect duplicate or skipped sources in the Inspector.
- Optionally apply each target's RectMask2D and Image-based Mask ancestors, including hidden stencil graphics. Refresh lists and target clipping on demand.
- Apply a screen-pixel margin to the merged contour and hit area. Add a centered stroke and feather without changing hit testing. Alpha fades reuse the committed shape.
- Expose RequestedRevision, CommittedRevision and SourceReport. Import the seven-step Interactive Mask Guide from Package Manager.

### Changed

- Project source meshes on the GPU and share a region across the selected Images. Existing precision masks retain their single binding with target clipping and edge effects off.
- Defer extraction when Canvas callbacks change the input during rebuild. Display and raycasts use the same committed snapshot.

### Fixed

- Include shared texel edges and corners consistently in rendering and hit tests. Withdraw stale hits after texture loss and discard readbacks when targets, exclusions or Image resources become invalid.
- Wait for the first layout before validating dimensions. Refresh selected Scene, Game and Prefab previews after a commit and retain the shape when only tint or raycast settings change.

## [3.0.0] - 2026-11-08

### Breaking changes

- The old rectangle component is now `FEasyUIRectMask`. Its script GUID and serialized rectangle settings are preserved, but rectangle consumer code must migrate to the new type. The `FEasyUIMask` name now refers to the precision component; some existing calls may still compile with different semantics.

### Added

- Dedicated `FEasyUIMask` precision component for one standard Simple Image's actual mesh, UV and texture Alpha, with asynchronous shared rendering/hit snapshots, explicit material resource configuration and selected-object GPU previews.
- Package extraction/coverage materials and shaders, precision Inspector status/quality/error reporting, host mapping invalidation, exact input comparison, material/atlas notifications and callback-safe resource ownership.

### Changed

- Preserve rectangle helper ownership and Scene editing under `FEasyUIRectMask`.
- Remove the P0 experiment switch, target-local probe, public diagnostic fields and P0 product menus. Precision rejects Sliced/Filled/Tiled, split Alpha and custom materials/effects; target ancestor visibility clipping is excluded.

### Fixed

- Retain precision edit/Prefab previews across Inspector replacements without forcing resampling, and use Canvas/observer dimensions instead of Editor-context Screen dimensions to detect host changes. Real selection, stage and lifecycle transitions still release preview resources.

- Advance edit-mode precision readback explicitly through the editor loop, including in-flight cleanup after deselection; retain the Player command-buffer readback path.

- Retain the P0 screen-region grid alignment and uniform downsampling pitch in the new precision component; representative P1 precision regression passed.

## [2.0.0] - 2026-10-28

### Fixed

- Restore CanvasRenderer material bindings after invalid configuration, alongside the mesh rebuild.

- Scoped Scene input to active Manual area editing and unified Inspector/handle edits through serialized properties and a coalesced main-thread refresh queue.
- Added resource-free edit/Prefab Stage previews and Undo/Redo refresh, with runtime inspection respecting inactive and disabled objects.
- Clipped forward and inverted meshes to the real outer rect, using non-overlapping quads and the same closed-boundary intersection for raycasts.
- Added serialized helper ownership, reload recovery and conservative cleanup that preserves user content and unowned objects.
- Guarded initialization against user hierarchy-callback reentry and released only this editor's captured handle control on exit/navigation.
- Converted target world corners through both root Canvas cameras into mask-local bounds, with explicit projection validation.
- Made Manual offsets and outer geometry respect the mask pivot, with per-axis negative-size normalization.
- Declared the Unity UI 1.0.0 package dependency and explicit Runtime/Editor references to `UnityEngine.UI`.
- Routed all five Scene handles through a compatibility helper using the rotation overload on older versions and the modern overload on Unity 2022.3 or newer.
- Added a shared committed bounds/inversion state, explicit versus automatic refresh paths, exact change detection and failure invalidation without deactivating the host.
- Scheduled a first refresh on enable, preserved requests raised during refresh, and guarded refresh reentry and initialization when a Canvas is missing. Initialization no longer hides the GameObject.

### Added

- Public `Close()` invalidates state and deactivates the host without resetting configuration.

### Changed

- Publish one complete UPM package from main with stable metadata; retire engine-specific branches as installation targets.
- Set the release baseline to Unity 2022.3 and use a major version for changed initialization, failure and coordinate semantics.

- Active components now attempt their first runtime refresh automatically, even with real-time updates disabled. Initialize the GameObject as inactive when it must start hidden.
- Rendering and raycast filtering read committed state rather than live configuration or helper existence.

### Documentation

- Replace outdated license/metadata warnings with actual manual acceptance results and explicit unverified platforms.
- Document direct Git installation, dependency resolution, pinned versions and the single-package release workflow.

## [1.0.0] - 2026-03-31

### Added

- Initial release
- Forward and inverted rectangular mask support
- Two area selection modes: Manual and UITarget
- Raycast filtering based on `raycastTarget`
- Optional real-time update (per-frame refresh)
- Custom Inspector with Scene view handles
- Undo support for all Scene edits
- Custom component icon
- `package.json` for Unity Package Manager installation

### Known Limitations

- Only rectangular mask shapes are supported in this version
