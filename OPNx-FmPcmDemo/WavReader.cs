

using System.Buffers.Binary;
using System.Text;

using static FmPcm.Program;



namespace FmPcm
{
	/// <summary>
	/// Loads PCM/float WAV files, downmixes them to mono, and resamples them to
	/// the 16 kHz rate used by the FM operator encoders.
	/// </summary>
	public class WavReader
	{
		const int TargetRate = 16000;
		
		public float[] Samples { get; }
		public int SampleRate { get; }
		public int Channels { get; }
		
		public int SourceSampleRate { get; }
		public int SourceChannels { get; }
		public int SourceBitsPerSample { get; }
		
		public int Length => Samples.Length;
		
		public double DurationSeconds => (double)Samples.Length / SampleRate;
		
		
		
		public WavReader(string FilePath)
		{
			ushort AudioFormat = 0;
			ushort SourceChannelCount = 0;
			int SourceRate = 0;
			ushort BitsPerSample = 0;
			ushort BlockAlign = 0;
			byte[]? AudioData = null;
			
			using (var Reader = new BinaryReader(File.OpenRead(FilePath))){
				var Riff = Encoding.ASCII.GetString(Reader.ReadBytes(4));
				if (Riff != "RIFF") throw new InvalidDataException("Invalid WAV file (missing RIFF header).");
				
				Reader.ReadInt32(); // file size
				
				var Wave = Encoding.ASCII.GetString(Reader.ReadBytes(4));
				if (Wave != "WAVE") throw new InvalidDataException("Invalid WAV file (missing WAVE header).");
				
				while ((Reader.BaseStream.Position + 8) <= Reader.BaseStream.Length){
					var ChunkId = Encoding.ASCII.GetString(Reader.ReadBytes(4));
					int ChunkSize = Reader.ReadInt32();
					long ChunkEnd = Reader.BaseStream.Position + ChunkSize;
					if (ChunkSize < 0 || ChunkEnd > Reader.BaseStream.Length) throw new InvalidDataException("Invalid WAV chunk size.");
					
					if (ChunkId == "fmt "){
						byte[] Fmt = Reader.ReadBytes(ChunkSize);
						if (Fmt.Length < 16) throw new InvalidDataException("Invalid WAV fmt chunk.");
						
						AudioFormat = BinaryPrimitives.ReadUInt16LittleEndian(Fmt.AsSpan(0));
						SourceChannelCount = BinaryPrimitives.ReadUInt16LittleEndian(Fmt.AsSpan(2));
						SourceRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(Fmt.AsSpan(4));
						BlockAlign = BinaryPrimitives.ReadUInt16LittleEndian(Fmt.AsSpan(12));
						BitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(Fmt.AsSpan(14));
						
						if (AudioFormat == 0xfffe){
							if (Fmt.Length < 40) throw new InvalidDataException("Invalid WAVE_FORMAT_EXTENSIBLE fmt chunk.");
							AudioFormat = BinaryPrimitives.ReadUInt16LittleEndian(Fmt.AsSpan(24));
						}
					} else if (ChunkId == "data"){
						AudioData = Reader.ReadBytes(ChunkSize);
					} else {
						Reader.BaseStream.Position = ChunkEnd;
					}
					
					Reader.BaseStream.Position = ChunkEnd + (ChunkSize & 1);
				}
			}
			
			if (AudioFormat != 1 && AudioFormat != 3) throw new InvalidDataException("WAV must be PCM or IEEE Float.");
			if (SourceChannelCount == 0) throw new InvalidDataException("WAV has no channels.");
			if (SourceRate <= 0) throw new InvalidDataException("WAV has an invalid sample rate.");
			if (BitsPerSample == 0) throw new InvalidDataException("WAV has an invalid bit depth.");
			if (AudioData == null) throw new InvalidDataException("WAV data chunk not found.");
			
			int BytesPerSample = (BitsPerSample + 7) / 8;
			int FrameSize = BlockAlign != 0? BlockAlign: SourceChannelCount * BytesPerSample;
			if (FrameSize < SourceChannelCount * BytesPerSample) throw new InvalidDataException("Invalid WAV block alignment.");
			
			int FrameCount = AudioData.Length / FrameSize;
			var Mono = new float[FrameCount];
			
			for (int Frame = 0; Frame < FrameCount; Frame++){
				int FrameOffset = Frame * FrameSize;
				double Sum = 0.0;
				
				for (int Channel = 0; Channel < SourceChannelCount; Channel++){
					int Offset = FrameOffset + (Channel * BytesPerSample);
					Sum += ReadSample(AudioData, Offset, AudioFormat, BitsPerSample);
				}
				
				Mono[Frame] = (float)(Sum / SourceChannelCount);
			}
			
			SourceSampleRate = SourceRate;
			SourceChannels = SourceChannelCount;
			SourceBitsPerSample = BitsPerSample;
			
			Samples = Resample(Mono, SourceRate, TargetRate);
			SampleRate = TargetRate;
			Channels = 1;
			
			clog($"WavReader : {FilePath} ({SourceRate} Hz, {SourceChannels} ch, {BitsPerSample} bit -> {TargetRate} Hz mono)");
			if (SourceChannelCount > 1){
				clog($"WARNING: {FilePath} has {SourceChannelCount} channels; downmixed to mono.");
				clog("         Split stereo files into separate mono files and use --pan <channel>=left|right.");
			}
		}
		
		
		
		static double ReadSample(byte[] Data, int Offset, ushort Format, int Bits)
		{
			if (Format == 3){
				if (Bits == 32) return BinaryPrimitives.ReadSingleLittleEndian(Data.AsSpan(Offset));
				if (Bits == 64) return BinaryPrimitives.ReadDoubleLittleEndian(Data.AsSpan(Offset));
				throw new InvalidDataException($"Unsupported float bit depth: {Bits}.");
			}
			
			return Bits switch {
				8 => (Data[Offset] - 128) / 128.0,
				16 => BinaryPrimitives.ReadInt16LittleEndian(Data.AsSpan(Offset)) / 32768.0,
				24 => ReadInt24(Data, Offset) / 8388608.0,
				32 => BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(Offset)) / 2147483648.0,
				_ => throw new InvalidDataException($"Unsupported PCM bit depth: {Bits}."),
			};
		}
		
		
		
		static int ReadInt24(byte[] Data, int Offset)
		{
			int Value = Data[Offset] | (Data[Offset + 1] << 8) | (Data[Offset + 2] << 16);
			if ((Value & 0x800000) != 0) Value |= unchecked((int)0xff000000);
			return Value;
		}
		
		
		
		static float[] Resample(float[] Input, int SourceRate, int TargetRate)
		{
			if (SourceRate == TargetRate || Input.Length == 0) return Input;
			
			int OutputLength = (int)Math.Round(Input.Length * (double)TargetRate / SourceRate);
			var Output = new float[OutputLength];
			
			for (int i = 0; i < OutputLength; i++){
				double Position = i * (double)SourceRate / TargetRate;
				int Index = (int)Math.Floor(Position);
				double Fraction = Position - Index;
				
				float A = Input[Math.Min(Index, Input.Length - 1)];
				float B = Input[Math.Min(Index + 1, Input.Length - 1)];
				Output[i] = (float)(A + ((B - A) * Fraction));
			}
			
			return Output;
		}
	}
}
