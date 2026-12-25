# One-page design sheets

One question per page, drawn to scale in SVG, dated, printable (open the `.html`
and print at 100%).

| Sheet | Question | Size |
|---|---|---|
| `sheets/1-one-week-inside-vintage-story` | How does one week with the dead play inside Vintage Story? | 11×17 |
| `sheets/2-the-running-server` | Where does a running server keep its dead, and what stops it overloading? | 11×17 |
| `sheets/3-what-makes-a-zombie-notice-you` | What makes a zombie notice you? | Letter |
| `sheets/4-can-a-bitten-player-be-saved` | Can a bitten player still be saved? | Letter |
| `sheets/5-how-long-does-a-base-hold` | How long does a base hold, tonight and by day 70? | Letter |

`drafts/` holds the first pass: 2.9.1 as it was found, with the gaps flagged.
`src/` draws them (`python3 sheet1_week.py`; needs Pillow and Liberation Sans). The
builder stops when text overflows a box or boxes overlap. When a number in the game
changes, change it here and bump the date in `common.py`.
