
using System.Buffers.Binary;



namespace FmPcm
{
	sealed class VgmChipStream
	{
		public required FmEncoder Encoder { get; init; }
		public required byte[] SingleVgm { get; init; }
		public required int RunupSamples { get; init; }
		public required int[] Channels { get; init; }
		public bool SecondInstance { get; set; }
	}
	
	
	
	/// <summary>Merges independently encoded single-chip VGMs into one VGM.</summary>
	static class VgmComposer
	{
		const int HeaderSize = 0x80;
		const int DataOffset = HeaderSize - 0x34;
		const uint VgmVersion = 0x00000150;
		const uint DualChipBit = 0x40000000;
		
		
		
		public static byte[] Compose(IReadOnlyList<VgmChipStream> Streams)
		{
			if (Streams.Count == 0) throw new InvalidOperationException("No chip streams to compose.");
			
			var Clocks = new Dictionary<int, uint>();
			var ActiveStreams = new List<VgmChipStream>();
			
			foreach (var Group in Streams.GroupBy(Stream => Stream.Encoder.VgmClockOffset)){
				var List = Group.ToList();
				string Family = List[0].Encoder.VgmFamily;
				
				if (List.Any(Stream => Stream.Encoder.VgmFamily != Family)){
					throw new InvalidOperationException(
						$"Cannot place {List[0].Encoder.DisplayName} and {List[1].Encoder.DisplayName} in the same VGM (both use clock offset 0x{Group.Key:X2}).");
				}
				
				ActiveStreams.Add(List[0]);
				if (List.Count > 1) ActiveStreams.Add(List[1]);
				
				uint BaseClock = List[0].Encoder.VgmClock & ~(DualChipBit | 0x80000000u);
				bool BMode = List.Take(Math.Min(List.Count, 2)).Any(Stream => Stream.Encoder.Id == "YM2610B");
				uint Clock = BaseClock | (BMode? 0x80000000u: 0u);
				
				if (List.Count > 1){
					List[1].SecondInstance = true;
					Clock |= DualChipBit;
				}
				
				Clocks[Group.Key] = Clock;
			}
			
			int MaxRunup = ActiveStreams.Max(Stream => Stream.RunupSamples);
			var Events = new List<VgmEvent>();
			long EndTime = 0;
			
			foreach (var Stream in ActiveStreams){
				long Shift = MaxRunup - Stream.RunupSamples;
				long StreamEnd = ParseSingleVgm(Stream, Shift, Events);
				EndTime = Math.Max(EndTime, StreamEnd);
			}
			
			Events.Sort((A, B) => {
				int ByTime = A.Time.CompareTo(B.Time);
				return (ByTime != 0)? ByTime: A.Sequence.CompareTo(B.Sequence);
			});
			
			var Data = new List<byte>();
			long Now = 0;
			foreach (var Event in Events){
				if (Event.Time > Now){
					WriteWait(Data, Event.Time - Now);
					Now = Event.Time;
				}
				Data.AddRange(Event.Bytes);
			}
			
			if (EndTime > Now){
				WriteWait(Data, EndTime - Now);
				Now = EndTime;
			}
			Data.Add(0x66);
			
			var Result = new byte[HeaderSize + Data.Count];
			var Header = Result.AsSpan(0, HeaderSize);
			
			Header[0] = (byte)'V';
			Header[1] = (byte)'g';
			Header[2] = (byte)'m';
			Header[3] = (byte)' ';
			
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x04..], (uint)(Result.Length - 4));
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x08..], VgmVersion);
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x18..], (uint)Now);
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x34..], DataOffset);
			
			foreach (var Pair in Clocks){
				BinaryPrimitives.WriteUInt32LittleEndian(Header[Pair.Key..], Pair.Value);
			}
			
			Data.CopyTo(Result, HeaderSize);
			return Result;
		}
		
		
		
		static long ParseSingleVgm(VgmChipStream Stream, long Shift, List<VgmEvent> Events)
		{
			byte[] Vgm = Stream.SingleVgm;
			int Offset = 0x34 + (int)BinaryPrimitives.ReadUInt32LittleEndian(Vgm.AsSpan(0x34));
			long Time = 0;
			
			while (Offset < Vgm.Length){
				byte Command = Vgm[Offset];
				
				if (Command >= 0x70 && Command <= 0x7f){
					Time += Command - 0x6f;
					Offset++;
					continue;
				}
				
				switch (Command){
					case 0x61:
						Time += BinaryPrimitives.ReadUInt16LittleEndian(Vgm.AsSpan(Offset + 1));
						Offset += 3;
						break;
					case 0x62:
						Time += 735;
						Offset++;
						break;
					case 0x63:
						Time += 882;
						Offset++;
						break;
					case 0x66:
						return Time + Shift;
					case >= 0x52 and <= 0x5f:{
						var Bytes = new byte[3];
						Array.Copy(Vgm, Offset, Bytes, 0, 3);
						if (Stream.SecondInstance) Bytes[0] = (byte)(Bytes[0] + 0x50);
						Events.Add(new VgmEvent(Time + Shift, Events.Count, Bytes));
						Offset += 3;
						break;
					}
					case 0xd0:{
						var Bytes = new byte[4];
						Array.Copy(Vgm, Offset, Bytes, 0, 4);
						if (Stream.SecondInstance) Bytes[1] |= 0x80;
						Events.Add(new VgmEvent(Time + Shift, Events.Count, Bytes));
						Offset += 4;
						break;
					}
					default:
						throw new InvalidDataException($"Unsupported VGM command 0x{Command:X2} in generated stream.");
				}
			}
			
			return Time + Shift;
		}
		
		
		
		static void WriteWait(List<byte> Data, long Samples)
		{
			while (Samples > 0){
				if (Samples <= 0x10){
					Data.Add((byte)(0x70 + (Samples - 1)));
					Samples = 0;
				} else if (Samples == 735){
					Data.Add(0x62);
					Samples = 0;
				} else if (Samples == 882){
					Data.Add(0x63);
					Samples = 0;
				} else {
					int Chunk = (int)Math.Min(Samples, 0xffff);
					Data.Add(0x61);
					Data.Add((byte)(Chunk & 0xff));
					Data.Add((byte)((Chunk >> 8) & 0xff));
					Samples -= Chunk;
				}
			}
		}
		
		
		
		readonly record struct VgmEvent(long Time, int Sequence, byte[] Bytes);
	}
}
