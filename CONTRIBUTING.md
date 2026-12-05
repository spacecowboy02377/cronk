# Contributing to Cronk

Thanks for wanting to make Cronk better :) Here's how it works.

## Your mods live in your fork

Cronk is made to be changed: open the repo in your coding agent and make him do whatever you like ([AGENTS.md](AGENTS.md) is the map). Keep those mods in your fork, and show them off in [Discussions](https://github.com/waltwildwest/cronk/discussions) with **#CronkMods**. I'd love to see what you build.

## Fixes and ports come back by pull request

Pull requests are welcome for:

- **bug fixes** in either app;
- **ports**: a new platform (Linux, for example) or another coding agent his session reader should follow.

For a port, open a [port proposal](https://github.com/waltwildwest/cronk/issues/new?template=port.yml) first so we can agree on the shape before you build it.

New features, new behaviours and changes to his art, acting or animations stay in forks: Cronk's art comes from the Creature Animation Workshop and isn't taken by pull request.

## Before you open one

- Keep every check green, and add a failing check for the bug you fix before fixing it:
  - Mac: `/usr/bin/python3 -B -m unittest discover -s tests`, `sh tests/check-calm.sh`, `tests/check-sign.sh`, and `./build.sh && tests/check-motion.sh` for anything you can see him do.
  - Windows: `dotnet test windows/Cronk.sln`.
- A change to what he does belongs in both apps (see [AGENTS.md](AGENTS.md)).
- Nothing about your sessions may leave the computer.

## License

By opening a pull request you agree that your code is released under the repo's [GPL-3.0](LICENSE) license.
