# Primer Lite Dock → J1 → DIP18

Odczyt KiCad 10 (netlista schematu oraz plik PCB). Numer oznacza pozycję J1, nie numer nóżki FPGA. J2/J3 odpowiadają ZIF i DIAG; są równoległe, DIAG nie jest zabezpieczonym wejściem.

| Funkcja | FPGA | J1 | Element | ZIF / DIAG |
|---|---|---|---|---|
| A0…7 | K11 L13 K13 K12 J12 H13 G11 H12 | 13…20 | U1, R17…24 | 14 13 12 11 8 7 6 10 |
| /OE /WE /RAS /CAS | G16 T11 P11 T12 | 8…11 | U2, R7…10 | 1 4 5 16 |
| DQ0…3 | K15 J15 K16 H14 | 2…5 | U3, R6 R5 R4 R3 | 2 3 15 17 |
| /OE U1, /OE U2 | T15 R11 | 26 12 | R14 R13 | — |
| /OE U3, DIR | H16 H15 | 6 7 | R11 R12 | — |
| EN | K14 | 1 | R16, U4.6 → U4.1 | 9 |
| GND | — | 33 35 36 | masa | 18 |
| +5, +3V3 | — | 37/38, 39/40 | zasilanie stałe | nie wprost |

Trigger N7 nie jest sygnałem J3. Osobno H11 CLK, T2 przycisk, T13 RX, M11 TX i PMOD 1,8 V F10/D11/D10 (READY/PASS/FAIL). Nie łączyć 5 V DIAG z GPIO FPGA. [CST](../fpga20kprimer/constraints/primer.cst).
