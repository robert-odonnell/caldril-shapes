using Caldril.Shapes.Model;
var row = new Contract([new("x", Domain.Numeric)]);
var sample = new Bag { ["hidden"] = true, ["x"] = 7 };
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(Interpreter.See([row], sample)));
Console.WriteLine(Search.Classify(row, new Contract([new("x", new Domain(7))])));
