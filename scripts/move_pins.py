"""Pin the panel and the site at their newest commit whose checks passed (.github/workflows/pins.yml)."""

import json
import os
import subprocess


OWNER = "nitrodevco"
# The folder each is pinned at, which is its repository's name too.
PARTS = ("turbo-admin", "turbo-web")
CHECKS = "quality.yml"
BOT = ("github-actions[bot]", "41898282+github-actions[bot]@users.noreply.github.com")


def run(*command):
    return subprocess.check_output(command, text=True).strip()


def api(path):
    return json.loads(run("gh", "api", path))


def newest_passed(runs):
    """The newest commit with a passed run; one that failed or still runs is not waited for."""
    return next((x["head_sha"] for x in runs if x["conclusion"] == "success"), None)


def move(part, api=api):
    """The commit to pin, or None when the pin stays: nothing newer passed, or it is not on top of it."""
    pinned = run("git", "rev-parse", f"HEAD:{part}")
    # Newest first.
    runs = api(f"repos/{OWNER}/{part}/actions/workflows/{CHECKS}/runs?branch=main&event=push&per_page=20")
    newest = newest_passed(runs["workflow_runs"])

    if newest is None or newest == pinned:
        return None

    status = api(f"repos/{OWNER}/{part}/compare/{pinned}...{newest}")["status"]

    if status != "ahead":
        print(f"{part}: {newest[:9]} is {status} compared to the pinned {pinned[:9]}, so the pin stays.")
        return None

    return newest


def main():
    moved = {part: commit for part in PARTS if (commit := move(part))}

    if not moved:
        print("Nothing newer passed its checks.")
        return

    for part, commit in moved.items():
        run("git", "update-index", "--cacheinfo", f"160000,{commit},{part}")

    said = " and ".join(f"{part} at {commit[:9]}" for part, commit in moved.items())
    run("git", "-c", f"user.name={BOT[0]}", "-c", f"user.email={BOT[1]}", "commit", "-m", f"Pin {said}")

    # Somebody pushed meanwhile: the next run does it on top of that.
    if subprocess.run(["git", "push", "origin", "HEAD:refs/heads/main"]).returncode != 0:
        print("main moved meanwhile. The next run pins them.")
        return

    run("gh", "workflow", "run", CHECKS, "--repo", os.environ["GITHUB_REPOSITORY"], "--ref", "main", "-f", "platforms=false")
    print(f"Pinned {said}.")


if __name__ == "__main__":
    main()
