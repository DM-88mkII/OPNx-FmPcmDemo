
namespace FmPcm
{
	internal class Program
	{
		sealed class ChipJob
		{
			public List<FmEncoder> Encoders = new();
			public bool SawChannel;
			public int? CurrentChannel;
			public SortedDictionary<int, List<string>> ChannelFiles = new();
			public SortedDictionary<int, ChannelPan> Pans = new();
			public List<string> DefaultFiles = new();
		}
		
		
		
		static int Main(string[] args)
		{
			if (args.Length == 0){
				PrintUsage();
				return 1;
			}
			
			string? Output = null;
			ushort Runup = 900;
			bool Normalize = true;
			bool HiRes = false;
			bool AllExpanded = false;
			ChipJob? CurrentJob = null;
			var Jobs = new List<ChipJob>();
			
			bool StartChip(string Text)
			{
				if (!TryParseChip(Text.ToLowerInvariant(), out string Chip)){
					clog($"Unknown chip '{Text}'.");
					return false;
				}
				
				if (Chip == "all"){
					if (Jobs.Count > 0){
						clog("--chip all must be the only chip section.");
						return false;
					}
					var Job = new ChipJob();
					Job.Encoders.AddRange(SelectEncoders("all"));
					Jobs.Add(Job);
					CurrentJob = Job;
					AllExpanded = true;
					return true;
				}
				
				if (AllExpanded){
					clog("Cannot add another chip after --chip all.");
					return false;
				}
				
				var NewJob = new ChipJob();
				NewJob.Encoders.AddRange(SelectEncoders(Chip));
				Jobs.Add(NewJob);
				CurrentJob = NewJob;
				return true;
			}
			
			ChipJob EnsureJob()
			{
				if (CurrentJob == null) StartChip("ym2612");
				return CurrentJob!;
			}
			
			for (int i = 0; i < args.Length; i++){
				string Arg = args[i];
				string? InlineValue = null;
				int Eq = Arg.IndexOf('=');
				if (Arg.StartsWith("--") && Eq > 0){
					InlineValue = Arg[(Eq + 1)..];
					Arg = Arg[..Eq];
				}
				
				switch (Arg){
					case "-h":
					case "--help":
						PrintUsage();
						return 0;
					case "-c":
					case "--chip":
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out string? ChipText)) return 1;
						if (!StartChip(ChipText!)) return 1;
						break;
					case "-o":
					case "--output":
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out Output)) return 1;
						break;
					case "--runup":
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out string? RunupText) || !ushort.TryParse(RunupText, out Runup)){
							clog("Invalid --runup value.");
							return 1;
						}
						break;
					case "--no-normalize":
					case "--raw":
						Normalize = false;
						break;
					case "--hi-res":
					case "--extra-operators":
						HiRes = true;
						break;
					case "--pan":{
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out string? PanText) || !TryParsePan(PanText!, out int PanChannel, out ChannelPan Pan)){
							clog("Invalid --pan value. Use --pan <channel>=left|right|both.");
							return 1;
						}
						var Job = EnsureJob();
						Job.Pans[PanChannel] = Pan;
						break;
					}
					case "-ch":
					case "--channel":{
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out string? ChannelText) || !int.TryParse(ChannelText, out int Channel) || Channel < 0){
							clog("Invalid --channel value.");
							return 1;
						}
						var Job = EnsureJob();
						Job.SawChannel = true;
						Job.CurrentChannel = Channel;
						if (!Job.ChannelFiles.ContainsKey(Channel)) Job.ChannelFiles[Channel] = new List<string>();
						break;
					}
					case "-i":
					case "--input":{
						if (!TryTakeValue(args, ref i, InlineValue, Arg, out string? InputPath)) return 1;
						var Job = EnsureJob();
						if (Job.CurrentChannel.HasValue){
							Job.ChannelFiles[Job.CurrentChannel.Value].Add(InputPath!);
						} else {
							Job.DefaultFiles.Add(InputPath!);
						}
						break;
					}
					default:
						if (Arg.StartsWith("-")){
							clog($"Unknown option '{Arg}'.");
							PrintUsage();
							return 1;
						}
						{
							var Job = EnsureJob();
							if (Job.CurrentChannel.HasValue){
								Job.ChannelFiles[Job.CurrentChannel.Value].Add(Arg);
							} else {
								Job.DefaultFiles.Add(Arg);
							}
						}
						break;
				}
			}
			
			if (Jobs.Count == 0){
				clog("No input files were supplied.");
				PrintUsage();
				return 1;
			}
			
			if (HiRes && AllExpanded){
				clog("--hi-res cannot be used with --chip all.");
				return 1;
			}
			
			if (HiRes){
				foreach (var Job in Jobs){
					var NewEncoders = new List<FmEncoder>();
					foreach (var Encoder in Job.Encoders){
						if (Encoder.Id == "YMF262"){
							NewEncoders.Add(new Ymf262HiResEncoder());
						} else if (Encoder.Id == "YMF278B"){
							NewEncoders.Add(new Ymf278BHiResEncoder());
						} else if (Encoder.SupportsHiRes){
							NewEncoders.Add(Encoder);
						} else {
							clog($"{Encoder.DisplayName} does not support --hi-res.");
							return 1;
						}
					}
					Job.Encoders = NewEncoders;
				}
			}
			
			foreach (var Job in Jobs){
				if (Job.SawChannel && Job.DefaultFiles.Count > 0){
					clog("Input files must be placed after a --channel group when --channel is used.");
					clog($"Unassigned: {string.Join(", ", Job.DefaultFiles)}");
					return 1;
				}
				if (Job.SawChannel && Job.ChannelFiles.Count == 0){
					clog("No input files were supplied for a chip section.");
					return 1;
				}
				if (!Job.SawChannel && Job.DefaultFiles.Count == 0){
					clog("No input files were supplied for a chip section.");
					return 1;
				}
			}
			
			var Cache = new Dictionary<string, WavReader>(StringComparer.OrdinalIgnoreCase);
			var Streams = new List<VgmChipStream>();
			var InstanceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			
			try
			{
				foreach (var Job in Jobs){
					foreach (var Encoder in Job.Encoders){
						if (InstanceCounts.TryGetValue(Encoder.VgmFamily, out int Count) && Count >= 2){
							clog($"Ignoring additional {Encoder.DisplayName} instance.");
							continue;
						}
						
						if (HiRes && !Encoder.SupportsHiRes){
							clog($"{Encoder.DisplayName} does not support --hi-res.");
							return 1;
						}
						
						int EffectiveChannels = HiRes? Encoder.HiResChannelCount: Encoder.ChannelCount;
						SortedDictionary<int, float[]> Signals;
						
						if (Job.SawChannel){
							Signals = new SortedDictionary<int, float[]>();
							
							foreach (var Pair in Job.ChannelFiles){
								if (Pair.Key >= EffectiveChannels){
									if (Job.Encoders.Count == 1){
										clog($"Channel {Pair.Key} is out of range for {Encoder.DisplayName} (0-{EffectiveChannels - 1}).");
										return 1;
									}
									continue;
								}
								if (Pair.Value.Count == 0) continue;
								Signals[Pair.Key] = MixFiles(Pair.Value, Cache, Normalize);
							}
							
							if (Signals.Count == 0){
								if (Job.Encoders.Count == 1){
									clog($"No valid channels for {Encoder.DisplayName}.");
									return 1;
								}
								continue;
							}
						} else {
							float[] Mixed = MixFiles(Job.DefaultFiles, Cache, Normalize);
							Signals = new SortedDictionary<int, float[]>();
							for (int Ch = 0; Ch < EffectiveChannels; Ch++) Signals[Ch] = Mixed;
						}
						
						if (Job.Pans.Count > 0 && !Encoder.SupportsPan){
							clog($"Warning: {Encoder.DisplayName} does not support stereo panning; --pan ignored.");
						}
						if (Encoder.SupportsPan && Job.Encoders.Count == 1){
							foreach (int PanChannel in Job.Pans.Keys){
								if (PanChannel >= EffectiveChannels){
									clog($"Pan channel {PanChannel} is out of range for {Encoder.DisplayName} (0-{EffectiveChannels - 1}).");
									return 1;
								}
							}
						}
						
						var SingleVgm = Encoder.Encode(Signals, Job.Pans, Runup, Normalize, HiRes);
						Streams.Add(new VgmChipStream {
							Encoder = Encoder,
							SingleVgm = SingleVgm,
							RunupSamples = Encoder.VgmRunupSamples(Runup),
							Channels = Signals.Keys.ToArray(),
						});
						InstanceCounts[Encoder.VgmFamily] = Count + 1;
					}
				}
			}
			catch (Exception Ex) when (Ex is IOException or InvalidDataException or UnauthorizedAccessException){
				clog($"Error: {Ex.Message}");
				return 1;
			}
			
			if (Streams.Count == 0){
				clog("No output was produced.");
				return 1;
			}
			
			byte[] Vgm;
			try {
				Vgm = VgmComposer.Compose(Streams);
			} catch (InvalidOperationException Ex) {
				clog($"Error: {Ex.Message}");
				return 1;
			}
			
			string FileName = Output ?? DefaultOutputName(Streams);
			if (Output == null && HiRes) FileName = System.IO.Path.ChangeExtension(FileName, null) + "_hires.vgm";
			try {
				System.IO.File.WriteAllBytes(FileName, Vgm);
			} catch (Exception Ex) when (Ex is IOException or UnauthorizedAccessException){
				clog($"Error: {Ex.Message}");
				return 1;
			}
			
			clog($"Wrote {FileName}");
			clog("=== Completed ===");
			return 0;
		}
		
		
		
		static bool TryTakeValue(string[] Args, ref int Index, string? InlineValue, string Option, out string? Value)
		{
			if (InlineValue != null){
				Value = InlineValue;
				return true;
			}
			if (Index + 1 >= Args.Length){
				clog($"Missing value for {Option}.");
				Value = null;
				return false;
			}
			Value = Args[++Index];
			return true;
		}
		
		
		
		static bool TryParsePan(string Text, out int Channel, out ChannelPan Pan)
		{
			Channel = 0;
			Pan = ChannelPan.Both;
			int Separator = Text.IndexOf('=');
			if (Separator < 0) Separator = Text.IndexOf(':');
			if (Separator <= 0) return false;
			if (!int.TryParse(Text[..Separator], out Channel) || Channel < 0) return false;
			
			switch (Text[(Separator + 1)..].Trim().ToLowerInvariant()){
				case "l":
				case "left":
					Pan = ChannelPan.Left;
					return true;
				case "r":
				case "right":
					Pan = ChannelPan.Right;
					return true;
				case "b":
				case "both":
				case "c":
				case "center":
				case "centre":
					Pan = ChannelPan.Both;
					return true;
				default:
					return false;
			}
		}
		
		
		
		static float[] MixFiles(IReadOnlyList<string> Paths, Dictionary<string, WavReader> Cache, bool Normalize)
		{
			if (Paths.Count == 0) throw new ArgumentException("No input files for this channel.", nameof(Paths));
			
			var Wavs = new WavReader[Paths.Count];
			for (int i = 0; i < Paths.Count; i++){
				if (!Cache.TryGetValue(Paths[i], out WavReader? Wav)){
					Wav = new WavReader(Paths[i]);
					Cache[Paths[i]] = Wav;
				}
				Wavs[i] = Wav;
			}
			
			if (Wavs.Length == 1) return Wavs[0].Samples;
			
			int MaxLength = Wavs.Max(Wav => Wav.Samples.Length);
			var Result = new float[MaxLength];
			double Scale = Normalize? (1.0 / Wavs.Length): 1.0;
			for (int i = 0; i < MaxLength; i++){
				double Sum = 0.0;
				foreach (var Wav in Wavs){
					if (i < Wav.Samples.Length) Sum += Wav.Samples[i];
				}
				Result[i] = (float)(Sum * Scale);
			}
			return Result;
		}
		
		
		
		static string DefaultOutputName(IReadOnlyList<VgmChipStream> Streams)
		{
			if (Streams.Count == 1){
				var Stream = Streams[0];
				return $"FmPcmDemo_{Stream.Encoder.Id}_{ChannelTag(Stream.Encoder, Stream.Channels)}.vgm";
			}
			
			var Ids = Streams.Select(Stream => Stream.Encoder.Id).ToList();
			if (Ids.Count == 2 && Ids[0] == Ids[1]) return $"FmPcmDemo_{Ids[0]}_x2.vgm";
			if (Ids.Count <= 3) return $"FmPcmDemo_{string.Join("+", Ids)}.vgm";
			return "FmPcmDemo_multi.vgm";
		}
		
		
		
		static string ChannelTag(FmEncoder Encoder, int[] Channels)
		{
			if (Channels.Length == Encoder.ChannelCount && Channels.SequenceEqual(Enumerable.Range(0, Encoder.ChannelCount))){
				return "all";
			}
			if (Channels.Length == 1) return $"ch{Channels[0]}";
			if (Channels.Length > 1 && Channels[^1] - Channels[0] == Channels.Length - 1){
				return $"ch{Channels[0]}-{Channels[^1]}";
			}
			return "ch" + string.Join("_", Channels);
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
		
		
		
		static void PrintUsage()
		{
			clog("FmPcm - FM operator PCM to VGM converter");
			clog("");
			clog("Usage:");
			clog("  FmPcm -c <chip> [-ch <n>] <file> [file...]");
			clog("  FmPcm -c <chip> -ch <n> <file> [file...] [-ch <m> <file>...]");
			clog("  FmPcm -c <chip> ... -c <chip> ... -o <out.vgm>");
			clog("  FmPcm -c <chip> -o <out.vgm> <file> [file...]");
			clog("");
			clog("Options:");
			clog("  -c, --chip <name>     add a chip section (default chip: ym2612)");
			clog("  -ch, --channel <n>    assign following input files to FM channel n (0-based)");
			clog("                        repeat for multiple channels; several files in one group are mixed");
			clog("  -i, --input <file>    add an input file (respects the current -ch group)");
			clog("  -o, --output <file>   output VGM path");
			clog("      --runup <n>       OPN phase runup in 44.1kHz samples (default: 900)");
			clog("      --no-normalize    do not attenuate for added files/channels (may clip)");
			clog("      --hi-res          use secondary operators / OPL3 4-op weighted slices");
			clog("      --pan <n>=<side>  hard-pan channel n: left, right, or both");
			clog("  -h, --help            show this help");
			clog("");
			clog("Chips: ym2612, ym2203, ym2608, ym2610, ym2610b, ym2151,");
			clog("       ym3812, ym3526, y8950, ymf262, ymf278b, all");
			clog("Aliases: opn2, opn, opna, opnb, opm, opl, opl2, opl3, opl4");
			clog("");
			clog("Without --channel, all input files in a chip section are mixed and sent");
			clog("to every FM channel of that chip. With --channel, every input file must");
			clog("belong to a channel group. Multiple files assigned to one channel are averaged.");
			clog("");
			clog("Multiple -c sections are combined into one VGM. The same chip may appear");
			clog("twice for VGM dual-chip mode; a third and later duplicate is ignored.");
			clog("");
			clog("Examples:");
			clog("  FmPcm -c ym2612 -ch 0 sample.wav");
			clog("  FmPcm -c ym2612 -ch 0 a.wav b.wav");
			clog("  FmPcm -c ym2151 -ch 0 a.wav -ch 1 b.wav");
			clog("  FmPcm -c ym2151 -ch 0 left.wav -ch 1 right.wav --pan 0=left --pan 1=right");
			clog("  FmPcm -c ym2612 -ch 0 a.wav -c ym2151 -ch 0 b.wav -o multi.vgm");
			clog("  FmPcm -c ym2612 -ch 0 a.wav -c ym2612 -ch 0 b.wav -o dual.vgm");
			clog("  FmPcm -c all a.wav b.wav -o allchips.vgm");
		}
		
		
		
		public static void clog(string Text) => Console.WriteLine(Text);
	}
}
