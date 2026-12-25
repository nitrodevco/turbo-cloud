"""ctx40 goes on in its running game: what lies on the other row, the rest of the corridor thrown at from beside the field, then the most range and snowballs."""
import re
src = open("scenario_ctx40.py").read().split("for k in \"AG\": trg")[0]
exec(src)
def T(x, y): return F[(x, y)]
note("b1 the snowball, the life and the snowball that lie"); walk(21, 6, 700); walk(21, 7, 700); walk(20, 7, 900); walk(17, 7, 2200)
note("b2 a mega taken"); walk(14, 7, 2200); walk(18, 4, 3500)
note("b2 the mega thrown"); use(T(18, 5), 0, 3500)
note("b3 the next one thrown"); use(T(18, 5), 0, 3500)
note("b4 the range that lies"); walk(11, 6, 4200); walk(11, 7, 900); walk(11, 4, 2200)
note("b4 thrown"); use(T(11, 5), 0, 3500)
for x in range(21, 29):
    note(f"b5 throw at {x}"); walk(x, 4, 5500 if x == 21 else 900); use(T(x, 5), 0, 2750); walk(x + 1, 5, 1000)
note("b6 back over the other row"); walk(29, 7, 1700); walk(22, 7, 4500)
note("b7 the reach now"); walk(20, 4, 2700); use(T(20, 5), 0, 3500)
note("b8 the second mega"); walk(12, 6, 5000); walk(12, 7, 900); walk(12, 4, 2200)
note("b8 thrown"); use(T(12, 5), 0, 4000)
note("b9 all the snowballs"); walk(16, 6, 3500)
for t in [T(16 + dx, y) for y in (5, 6, 7) for dx in (0, 1, -1)]: use(t, 0, 180)
steps.append(["wait", 9000])
write("ctx40", ["@team.color", "@team.score", "@teams.red.score"], part="b")
