using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class SavedOptionsTests
{
    static readonly string SavedEngines = """
        {
          "engines": [
            {
              "id": "6f1c2a34-5b0e-4d1f-9a77-0c1de2f3a4b5",
              "name": "Stockfish 19",
              "launch": {
                "command": "/engines/stockfish",
                "arguments": "",
                "workingDirectory": ""
              },
              "options": [
                {
                  "type": "spin",
                  "default": 0,
                  "min": -100,
                  "max": 100,
                  "name": "Contempt"
                },
                {
                  "type": "check",
                  "default": false,
                  "name": "Ponder"
                },
                {
                  "type": "combo",
                  "default": "Very Solid",
                  "choices": [
                    "Very Solid",
                    "Risky"
                  ],
                  "name": "Play Style"
                },
                {
                  "type": "string",
                  "default": "",
                  "name": "Debug Log File"
                },
                {
                  "type": "button",
                  "name": "Clear Hash"
                }
              ],
              "overrides": {
                "Contempt": "-20",
                "Debug Log File": "/logs/my engine.txt"
              }
            }
          ]
        }
        """.ReplaceLineEndings();

    static readonly string SavedTournament = """
        {
          "name": "Winter Cup",
          "pgnFile": "cup.pgn",
          "entrants": [
            {
              "engine": {
                "id": "6f1c2a34-5b0e-4d1f-9a77-0c1de2f3a4b5",
                "name": "Stockfish 19",
                "launch": {
                  "command": "/engines/stockfish",
                  "arguments": "",
                  "workingDirectory": ""
                },
                "options": [
                  {
                    "type": "spin",
                    "default": 0,
                    "min": -100,
                    "max": 100,
                    "name": "Contempt"
                  },
                  {
                    "type": "check",
                    "default": false,
                    "name": "Ponder"
                  },
                  {
                    "type": "combo",
                    "default": "Very Solid",
                    "choices": [
                      "Very Solid",
                      "Risky"
                    ],
                    "name": "Play Style"
                  },
                  {
                    "type": "string",
                    "default": "",
                    "name": "Debug Log File"
                  },
                  {
                    "type": "button",
                    "name": "Clear Hash"
                  }
                ],
                "overrides": {
                  "Contempt": "-20",
                  "Debug Log File": "/logs/my engine.txt"
                }
              },
              "options": {
                "Play Style": "Risky"
              },
              "ponders": false,
              "clock": {
                "kind": "perMove",
                "time": "00:00:01"
              },
              "margin": "00:00:00.1000000"
            },
            {
              "engine": {
                "id": "0b9f8e7d-1111-4222-8333-444455556666",
                "name": "Bare",
                "launch": {
                  "command": "bare",
                  "arguments": "",
                  "workingDirectory": ""
                },
                "options": [],
                "overrides": {}
              },
              "options": {},
              "ponders": false,
              "clock": {
                "kind": "perMove",
                "time": "00:00:01"
              },
              "margin": "00:00:00.1000000"
            }
          ],
          "format": {
            "kind": "knockout"
          },
          "gamesPerPairing": 2,
          "swapColors": true,
          "opening": {
            "kind": "standard"
          },
          "openingRepeats": 1,
          "adjudication": {},
          "wait": "00:00:00",
          "concurrency": 1,
          "recoverCrashes": false,
          "saveUnfinished": false,
          "games": []
        }
        """.ReplaceLineEndings();

    static readonly string[] SavedDefaults = ["Contempt 0", "Ponder false", "Play Style Very Solid", "Debug Log File ", "Clear Hash "];

    [Test]
    public async Task EngineList_SavedByAnEarlierVersion_LoadsAndSavesTheSameText()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.EnginesFile, SavedEngines);

        var list = EngineList.Load(folder.EnginesFile);
        var loaded = list.Entries.Single();
        list.Put(loaded);

        using (Assert.Multiple())
        {
            await Assert.That(list.Problem).IsEqualTo(SavedFileProblem.None);
            await Assert.That(Defaults(loaded)).IsEquivalentTo(SavedDefaults, CollectionOrdering.Matching);
            await Assert.That(File.ReadAllText(folder.EnginesFile)).IsEqualTo(SavedEngines);
        }
    }

    [Test]
    public async Task Tournament_SavedByAnEarlierVersion_LoadsAndSavesTheSameText()
    {
        using var folder = new TestFolder();
        var file = new TournamentFile(folder.Write("cup.tournament.json", SavedTournament));

        var read = TournamentFile.TryRead(file.Path, out var record, out _);
        File.Delete(file.Path);
        var saved = read && file.TrySave(record!);

        using (Assert.Multiple())
        {
            await Assert.That((read, saved)).IsEqualTo((true, true));
            await Assert.That(Defaults(record!.Plan.Entrants[0].Entry)).IsEquivalentTo(SavedDefaults, CollectionOrdering.Matching);
            await Assert.That(File.ReadAllText(file.Path)).IsEqualTo(SavedTournament);
        }
    }

    static IEnumerable<string> Defaults(EngineEntry entry) => entry.Options.Select(option => $"{option.Name} {option.DefaultText}");
}
