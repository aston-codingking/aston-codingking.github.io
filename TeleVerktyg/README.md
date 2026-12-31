# TeleVerktyg för Revit 2025

Tillägg för teleprojektering. Lägger till fliken **Tele** i Revit med fem knappar.

| Knapp | Vad den gör |
|---|---|
| **Numrera uttag** | Numrerar med BIP-koder från bipkoder.se, t.ex. `B3X101` för ett datauttag. Du kontrollerar koden för varje familjetyp och godkänner listan innan något skrivs. |
| **Rödmarkera utan nummer** | Färgar objekt utan nummer röda i den aktiva vyn. Färgen försvinner när objektet får ett nummer. Klicka igen för att ta bort markeringen. |
| **Kontrollera** | Hittar objekt utan nummer, dubblettnummer, objekt utan rum och likadana objekt ovanpå varandra. |
| **Kabellängder** | Uppskattar längden från varje uttag till närmaste rack och varnar över 90 m (går att ändra). Kan skriva längden till en parameter. |
| **Mängdförteckning** | Antal apparater samt meter kabel, kabelstege och rör, per plan och typ och eventuellt per rum och fas. Har kolumner för BIP-kod och BSABwr. |

Alla resultat kan sorteras, exporteras till Excel (CSV) och visas i modellen.

## Installera

1. Stäng Revit.
2. Ladda ner `dist/TeleVerktyg-Revit2025.zip` och packa upp den.
3. Dubbelklicka på `installera.cmd`.
4. Starta Revit 2025. Välj **Always Load** när Revit frågar om det osignerade tillägget.

Manuellt: kopiera `TeleVerktyg.addin` och mappen `TeleVerktyg` till `%AppData%\Autodesk\Revit\Addins\2025`.
Ta bort samma två för att avinstallera.

## BIP-koder

- **Typ:** `B3X101` = kod `B3X1` (datauttag) + löpnummer `01`. Alla uttag av samma familjetyp har samma TypeID. Skrivs till parametern `TypeID` om projektet har den. `BSABwr` fylls i på samma sätt.
- **Enskilt objekt:** `B3X101`, `B3X102` ... = kod + löpnummer. Skrivs till Mark eller den parameter du väljer.
- **Antal siffror:** små x i BIP-listan är platshållare för löpnumret. `xx` ger två siffror och `xxx` tre. Stort X hör till koden.
- Finns fler än 99 objekt med samma kod fortsätter numren med 100. Använd mönstret `{bip}{nr:3}` om alla ska ha tre siffror.
- Koden hämtas i första hand från TypeID i modellen, sedan från ditt sparade val och sist som ett förslag utifrån familjens namn.
- Typer utan kod numreras inte. BIP saknar till exempel en egen kod för trådlösa accesspunkter, så där väljer du själv.
- Listan hämtas från bipkoder.se högst en gång i veckan. Utan nätverk används den senast hämtade eller den som följer med.

## Kabelmängder

Välj i **Mängdförteckning** om kablarna ska uppskattas från rack som du pekar ut eller hämtas från elkretsar i modellen.
Skriv kabeltyp per kategori, eller läs den från en parameter. Uppskattningen räknar en kabel från varje apparat till racket.
Slingor, t.ex. brandlarm, blir därför för långa. Använd elkretsar för dem.

## Bra att veta

- **Rödmarkeringen** är ett vyfilter med namnet "TeleVerktyg - saknar nummer". Styrs vyns filter av en vymall frågar tillägget innan mallen ändras.

- **Rum** söks i din modell, sedan i länkade modeller (t.ex. A-modellen, som måste vara inläst) och sist bland Spaces.
- **Mönsterfält:** `{bip}` BIP-kod, `{typeid}` TypeID, `{plan}` planets namn, `{plannr}` första talet i plannamnet, `{rum}` rumsnummer, `{nr}` löpnummer med så många siffror som BIP anger, `{nr:3}` löpnummer med tre siffror.
- **Kabellängden är en uppskattning:** upp till kanalisationen, vinkelrätt längs modellens x- och y-axlar, ned till racket, plus påslag och reserv. Den följer inte ritade stegar. Står huset snett mot axlarna blir längden för lång.
- Rivna objekt och objekt i alternativa designförslag tas inte med.
- Objekt som en kollega har lånat, eller som ligger i grupper med låst parameter, hoppas över och redovisas.

## Bygga själv

Kräver .NET 8 SDK.

```
dotnet build src -c Release
dotnet test tests
```
