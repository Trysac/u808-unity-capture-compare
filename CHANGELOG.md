# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Add the results of the engine run of 2027-01-01 in `evidence/`, and state the tested level and engine in the README.
- Added an engine-free capture comparison core: PNG codec, three-measure image comparison, C4/C5 schemas and validator, capture session interfaces, and compare, sheet and approve commands.
- Added the command line project and a Unity editor package that captures scenes, cameras and states in batch mode.
- Initial project structure from the factory utility template.

### Fixed

- Write the command line output as UTF-8 on Windows when it is redirected to a file.
