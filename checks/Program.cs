using DellFanControl;

const string manual = "raw 0x30 0x30 0x01 0x00";
const string speed = "raw 0x30 0x30 0x02 0xff 0x23";
const string auto = "raw 0x30 0x30 0x01 0x01";
var calls = new List<string>();
bool rejectSpeed = false;
var client = new IpmiClient((connection, args, token) =>
{
    var command = string.Join(" ", args);
    calls.Add(command);
    var error = rejectSpeed && command == speed ? "rejected" : "";
    return Task.FromResult(new IpmiResult(0, "", error, TimeSpan.Zero, command));
});
client.Connection = new() { Host = "example.invalid", User = "test", Password = Guid.NewGuid().ToString() };

var success = await client.ApplyFixedAsync(35);
if (!success.Ok || !calls.SequenceEqual([manual, speed]))
    throw new Exception("Successful apply must leave the controller in manual mode.");

calls.Clear();
rejectSpeed = true;
var failure = await client.ApplyFixedAsync(35);
if (failure.Ok || !failure.AutoRestored || !calls.SequenceEqual([manual, speed, auto]))
    throw new Exception("Rejected speed must trigger automatic control recovery.");

Console.WriteLine("Fixed speed and automatic recovery passed.");
