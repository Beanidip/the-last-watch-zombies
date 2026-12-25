from sheetlib import *
DATE = "2026-12-25"
def meta(status="AS BUILT", who="players, designers, testers"):
    return [f"{DATE}  {status}  v2.10.0", "Default settings, Vintage Story 1.22.7", "For: " + who]
