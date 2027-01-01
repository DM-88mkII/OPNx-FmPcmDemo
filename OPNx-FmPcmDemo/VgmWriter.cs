
using System.Buffers.Binary;



namespace FmPcm
{
	/// <summary>Small VGM 1.50 writer: commands, waits, and the chip clock header.</summary>
	sealed class VgmWriter
	{
		const int HeaderSize = 0x80;
		const int DataOffset = HeaderSize - 0x34;
		const uint VgmVersion = 0x00000150;
		
		readonly List<byte> m_Data = new();
		readonly uint m_Clock;
		readonly int m_ClockOffset;
		int m_PendingWait;
		long m_TotalSamples;
		
		
		
		public VgmWriter(uint Clock, int ClockOffset)
		{
			m_Clock = Clock;
			m_ClockOffset = ClockOffset;
		}
		
		
		
		public void Write(byte Command, byte Register, byte Value)
		{
			FlushWait();
			m_Data.Add(Command);
			m_Data.Add(Register);
			m_Data.Add(Value);
		}
		
		
		
		public void Write4(byte Command, byte A, byte B, byte C)
		{
			FlushWait();
			m_Data.Add(Command);
			m_Data.Add(A);
			m_Data.Add(B);
			m_Data.Add(C);
		}
		
		public void AddWait(int Samples)
		{
			if (Samples < 0) throw new ArgumentOutOfRangeException(nameof(Samples));
			m_PendingWait += Samples;
		}
		
		
		
		public void FlushWait()
		{
			int Remain = m_PendingWait;
			m_PendingWait = 0;
			
			while (Remain > 0){
				if (Remain <= 0x10){
					m_Data.Add((byte)(0x70 + (Remain - 1)));
					m_TotalSamples += Remain;
					Remain = 0;
				} else if (Remain == 735){
					m_Data.Add(0x62);
					m_TotalSamples += 735;
					Remain = 0;
				} else if (Remain == 882){
					m_Data.Add(0x63);
					m_TotalSamples += 882;
					Remain = 0;
				} else {
					int Chunk = Math.Min(Remain, 0xffff);
					m_Data.Add(0x61);
					m_Data.Add((byte)((Chunk >> 0) & 0xff));
					m_Data.Add((byte)((Chunk >> 8) & 0xff));
					m_TotalSamples += Chunk;
					Remain -= Chunk;
				}
			}
		}
		
		
		
		public byte[] Build()
		{
			FlushWait();
			m_Data.Add(0x66);
			
			var Result = new byte[HeaderSize + m_Data.Count];
			var Header = Result.AsSpan(0, HeaderSize);
			
			Header[0] = (byte)'V';
			Header[1] = (byte)'g';
			Header[2] = (byte)'m';
			Header[3] = (byte)' ';
			
			// EOF offset (file size - 4)
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x04..], (uint)(Result.Length - 4));
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x08..], VgmVersion);
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x18..], (uint)m_TotalSamples);
			BinaryPrimitives.WriteUInt32LittleEndian(Header[0x34..], DataOffset);
			BinaryPrimitives.WriteUInt32LittleEndian(Header[m_ClockOffset..], m_Clock);
			
			m_Data.CopyTo(Result, HeaderSize);
			return Result;
		}
	}
}
