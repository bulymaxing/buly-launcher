"""Text of the GitHub release, made from notes.json."""
import json, os
n = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'notes.json'), encoding='utf-8'))
print(f"**{' '.join(n['headline'])}**\n"); print('\n'.join(f'- **{t}:** {x}' for t, x in n['items']))
print('\n**Install:** download `BULY-Setup.exe` below and run it. Windows may warn about an unknown app, because the installer is not signed: **More info → Run anyway**. Already have BULY? Just restart it.')
print('\nBULY contains no game files. You need your own legally obtained copy of the game.')
