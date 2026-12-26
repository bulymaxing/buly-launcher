# BULY engine (experiment)

This branch builds the emulator BULY runs on from its source. It is separate from the app: BULY's updates read only `main`, and nothing here is released.

- `source.txt`: where the source comes from, its version and exact commit
- `patches`: BULY's own changes, applied on top in the order of their names
- `.github/workflows/engine.yml`: the build

The emulator is [KytyPS5](https://github.com/KytyPS5/KytyPS5), based on [Kyty](https://github.com/InoriRus/Kyty), with NHL 27 changes by [duy64](https://github.com/duy64/KytyPS5-nhl) and [Faceoff](https://github.com/MatusRiedl/nhl27-pc-faceoff). It is under the GPL-2.0, and so are the patches in this branch. The game is not included.

## Speed profile
`own.profdata` is a profile of a match, recorded with this exact source and clang 19.1.5. It replaces the older one in the source.
To record a new one put `record` in `mode.txt`, and set `LLVM_PROFILE_FILE=nhl27.profraw` for the game: without it every save adds the file to itself.
