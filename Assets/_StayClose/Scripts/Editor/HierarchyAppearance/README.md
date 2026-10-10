# Hierarchy Appearance

Farby a ikony objektov v Hierarchy pre Unity 6000.3.23f1. Nástroj sa zapne automaticky po kompilácii.

## Používanie

1. Uložte scénu a prejdite myšou nad objekt v Hierarchy.
2. Kliknite na paletu vpravo alebo použite pravé tlačidlo → **Stay Close → Vzhľad v Hierarchy…**.
3. Farba: prvé kliknutie upraví výber, druhé rovnaké kliknutie aj potomkov, tretie obnoví predvolenú farbu výberu aj potomkov (X). Ikona: prvé kliknutie ju nastaví na výbere, druhé rovnaké kliknutie ju zruší. Ikony nikdy nemenia potomkov. Nie je potrebný rýchly dvojklik.

Pre hromadnú úpravu vyberte viac objektov a otvorte paletu na jednom z nich. Farby a ikony majú nezávislé stavy kliknutí. **X** hore odstráni farbu, **X** pri ikonách obnoví predvolenú ikonu iba na výbere. Popup nemá tooltipy a zostáva otvorený až do kliknutia mimo neho alebo Escape. Zmeny podporujú Undo/Redo.

Paleta obsahuje 40 bielych ikon pre prostredie, postavy, gameplay a systémy Stay Close. Špecifické symboly (líška, mláďa, brloh, čuch, pasce a ďalšie) sa generujú priamo v Editore; nepotrebujú externé assety. Pôvodné uložené Unity ikony zostávajú podporované a zobrazujú sa tiež bielo.

## Ukladanie a obmedzenia

- Nastavenia sa ukladajú do `ProjectSettings/StayCloseHierarchyAppearance.asset`. Commitnite ho spolu so skriptmi, scénami a ich `.meta` súbormi.
- Scéna musí byť aspoň raz uložená. Nástroj je vypnutý počas Play Mode a nepodporuje Prefab Mode; upravujte inštancie v bežnej scéne.
- Rekurzívne použitie platí iba pre aktuálnych potomkov. Nové a duplikované objekty začínajú s predvoleným vzhľadom.

Zapnutie/vypnutie a čistenie starých záznamov nájdete v **Tools → Stay Close → Hierarchy Appearance**.
