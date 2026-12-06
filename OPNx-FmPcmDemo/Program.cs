

namespace FmPcm
{
	internal class Program
	{
		static void Main(string[] args)
		{
			ushort Runup = 900;
			string Chip = "all";
			int ArgIndex = 0;
			
			if (args.Length > 0){
				string First = args[0].ToLowerInvariant();
				if (TryParseChip(First, out string Selected)){
					Chip = Selected;
					ArgIndex = 1;
				} else if (!ushort.TryParse(First, out Runup)){
					clog($"Unknown chip '{args[0]}'.");
					clog("Usage: FmPcm [all|ym2612|ym2151|ym3812|ym3526|y8950|ymf262] [runup]");
					return;
				}
			}
			
			if (args.Length > ArgIndex) ushort.TryParse(args[ArgIndex], out Runup);
			
			var WavA = new WavReader("16KHz32bitFloatMonoA.wav");
			var WavB = new WavReader("16KHz32bitFloatMonoB.wav");
			
			foreach (var Encoder in SelectEncoders(Chip)){
				var Vgm = Encoder.Encode(WavA.Samples, WavB.Samples, Runup);
				var FileName = $"FmPcmDemo_{Encoder.Id}.vgm";
				System.IO.File.WriteAllBytes(FileName, Vgm);
				clog($"{Encoder.DisplayName} : {FileName}");
				
				if (Encoder.Id == "YM2612") System.IO.File.WriteAllBytes("FmPcmDemo.vgm", Vgm);
			}
			
			clog("=== Completed ===");
		}
		
		
		
		static bool TryParseChip(string Text, out string Chip)
		{
			Chip = Text switch {
				"all" => "all",
				"ym2612" or "opn2" => "YM2612",
				"ym2203" or "opn" => "YM2203",
				"ym2608" or "opna" => "YM2608",
				"ym2610" or "opnb" => "YM2610",
				"ym2610b" => "YM2610B",
				"ym2151" or "opm" => "YM2151",
				"ym3812" or "opl2" => "YM3812",
				"ym3526" or "opl" => "YM3526",
				"y8950" => "Y8950",
				"ymf262" or "opl3" => "YMF262",
				"ymf278b" or "opl4" => "YMF278B",
				_ => "",
			};
			return Chip.Length > 0;
		}
		
		
		
		static IEnumerable<FmEncoder> SelectEncoders(string Chip)
		{
			var All = new FmEncoder[] {
				new Ym2612Encoder(),
				new Ym2203Encoder(),
				new Ym2608Encoder(),
				new Ym2610Encoder(),
				new Ym2610BEncoder(),
				new Ym2151Encoder(),
				new Ym3812Encoder(),
				new Ym3526Encoder(),
				new Y8950Encoder(),
				new Ymf262Encoder(),
				new Ymf278BEncoder(),
			};
			
			if (Chip == "all") return All;
			return All.Where(Encoder => string.Equals(Encoder.Id, Chip, StringComparison.OrdinalIgnoreCase));
		}
		
		
		
		public static void clog(string Text) => Console.WriteLine(Text);
	}
}
