


using System.Text;
using System.Diagnostics;



namespace FmPcm
{
	public class WavReader
	{
		public float[] Samples { get; init; }
		public int SampleRate { get; init; }
		public int Channels { get; init; }
		
		public int Length => Samples.Length;
		
		public double DurationSeconds => (double)Samples.Length / SampleRate;
		
		
		
		public WavReader(string FilePath)
		{
			using (var Reader = new BinaryReader(File.OpenRead(FilePath))){
				// RIFF header
				var Riff = Encoding.ASCII.GetString(Reader.ReadBytes(4));
				if (Riff != "RIFF") throw new InvalidDataException("Invalid WAV file.");
				
				Reader.ReadInt32(); // File size
				
				var Wave = Encoding.ASCII.GetString(Reader.ReadBytes(4));
				if (Wave != "WAVE") throw new InvalidDataException("Invalid WAV format.");
				
				short AudioFormat = 0;
				short Channels = 0;
				int SampleRate = 0;
				short BitsPerSample = 0;
				byte[]? AudioData = null;
				
				// Read chunks
				while ((Reader.BaseStream.Position + 8) <= Reader.BaseStream.Length){
					var ChunkId = Encoding.ASCII.GetString(Reader.ReadBytes(4));
					var ChunkSize = Reader.ReadInt32();
					var ChunkEnd = Reader.BaseStream.Position + ChunkSize;
					if (ChunkEnd > Reader.BaseStream.Length) throw new InvalidDataException("Invalid WAV chunk size.");
					
					if (ChunkId == "fmt "){
						AudioFormat = Reader.ReadInt16();
						Channels = Reader.ReadInt16();
						SampleRate = Reader.ReadInt32();
						
						Reader.ReadInt32(); // Byte rate
						Reader.ReadInt16(); // Block align
						
						BitsPerSample = Reader.ReadInt16();
					} else if (ChunkId == "data"){
						AudioData = Reader.ReadBytes(ChunkSize);
					}
					
					// Skip remaining chunk data and padding
					Reader.BaseStream.Position = ChunkEnd + (ChunkSize & 1);
				}
				
				// Validate format
				if (AudioFormat != 3) throw new InvalidDataException("WAV must be IEEE Float format (format code 3).");
				if (Channels != 1) throw new InvalidDataException("WAV must be mono.");
				if (SampleRate != 16000) throw new InvalidDataException("WAV must be 16000 Hz.");
				if (BitsPerSample != 32) throw new InvalidDataException("WAV must be 32-bit float.");
				if (AudioData == null) throw new InvalidDataException("WAV data chunk not found.");
				if ((AudioData.Length % 4) != 0) throw new InvalidDataException("Invalid float audio data size.");
				
				// Convert bytes to float array
				var SampleCount = AudioData.Length / 4;
				Samples = new float[SampleCount];
				
				for (int i = 0; i < SampleCount; i++){
					Samples[i] = BitConverter.ToSingle(AudioData, (i * 4));
				}
				
				this.SampleRate = SampleRate;
				this.Channels = Channels;
			}
			
			clog($"WavReader : {FilePath}");
		}
		
		
		
		static void clog(string Text) => Debug.WriteLine(Text);
	}
}
