# TeleVerktyg för Revit 2025

Tillägg för teleprojektering. Lägger till fliken **Tele** i Revit med fyra knappar.

| Knapp | Vad den gör |
|---|---|
| **Numrera uttag** | Numrerar plan för plan och rum för rum enligt ett eget mönster, t.ex. `{plannr}-{nr:3}` → `10-001`. Upptagna nummer hoppas över. Du godkänner listan innan något skrivs. |
| **Kontrollera** | Hittar objekt utan nummer, dubblettnummer, objekt utan rum och likadana objekt ovanpå varandra. |
| **Kabellängder** | Uppskattar längden från varje uttag till närmaste rack och varnar över 90 m (går att ändra). Kan skriva längden till en parameter. |
| **Mängdförteckning** | Antal per plan och typ, eventuellt per rum och fas, samt meter kabelstege och rör. |

Alla resultat kan sorteras, exporteras till Excel (CSV) och visas i modellen.

## Installera

1. Stäng Revit.
2. Ladda ner `dist/TeleVerktyg-Revit2025.zip` och packa upp den.
3. Dubbelklicka på `installera.cmd`.
4. Starta Revit 2025. Välj **Always Load** när Revit frågar om det osignerade tillägget.

Manuellt: kopiera `TeleVerktyg.addin` och mappen `TeleVerktyg` till `%AppData%\Autodesk\Revit\Addins\2025`.
Ta bort samma två för att avinstallera.

## Bra att veta

- **Rum** söks i din modell, sedan i länkade modeller (t.ex. A-modellen, som måste vara inläst) och sist bland Spaces.
- **Mönsterfält:** `{plan}` planets namn, `{plannr}` första talet i plannamnet, `{rum}` rumsnummer, `{nr}` löpnummer, `{nr:3}` löpnummer med tre siffror.
- **Kabellängden är en uppskattning:** upp till kanalisationen, vinkelrätt längs modellens x- och y-axlar, ned till racket, plus påslag och reserv. Den följer inte ritade stegar. Står huset snett mot axlarna blir längden för lång.
- Rivna objekt och objekt i alternativa designförslag tas inte med.
- Objekt som en kollega har lånat, eller som ligger i grupper med låst parameter, hoppas över och redovisas.

## Bygga själv

Kräver .NET 8 SDK.

```
dotnet build src -c Release
dotnet test tests
```
