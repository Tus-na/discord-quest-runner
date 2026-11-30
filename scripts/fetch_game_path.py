import json
import re
import sys
import urllib.request

API_URL = "https://discord.com/api/v9/applications/detectable"


def slugify(name: str) -> str:
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")


def main():
    if len(sys.argv) < 2:
        print("Usage: python scripts/fetch_game_path.py <game_name>")
        sys.exit(1)

    keyword = " ".join(sys.argv[1:]).lower()
    req = urllib.request.Request(API_URL, headers={"User-Agent": "Mozilla/5.0"})
    with urllib.request.urlopen(req, timeout=15) as resp:
        games = json.loads(resp.read().decode("utf-8"))

    results = []
    for game in games:
        name = game.get("name", "")
        if keyword in name.lower():
            win_exes = [
                e["name"]
                for e in game.get("executables", [])
                if e.get("os") == "win32" and e.get("name", "").endswith(".exe")
            ]
            if win_exes:
                results.append({
                    "game_name": name,
                    "branch": slugify(name),
                    "exe_path": win_exes[0] if len(win_exes) == 1 else win_exes,
                })

    print(json.dumps(results[:10], indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
