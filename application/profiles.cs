#:project src/Core/Core.csproj
#:property PublishAot=false
using DramTester.Core;
using System.Text.Json;

var folder=Path.GetFullPath(args[0]);
Directory.CreateDirectory(folder);
double mhz=double.Parse(args[1],System.Globalization.CultureInfo.InvariantCulture);
foreach(int speed in TimingProfile.Speeds)
{
    var t=TimingProfile.Create(speed,mhz);
    if(t.Validate().Length>0) throw new InvalidDataException(string.Join(", ",t.Validate()));
    var text=JsonSerializer.Serialize(t,new JsonSerializerOptions{WriteIndented=true});
    File.WriteAllText(Path.Combine(folder,$"generic-{speed}-{mhz:g}MHz.json"),text+Environment.NewLine);
}
