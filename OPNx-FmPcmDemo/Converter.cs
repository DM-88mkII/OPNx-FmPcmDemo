


using System.Diagnostics;
using System.Buffers.Binary;



namespace FmPcm
{
	class Converter
	{
		const int TlMax = 127;
		const float TlStep = -0.75f;
		
		
		
		public static sbyte[] WavToPcm(float[] aWav)
		{
			var Result = new sbyte[aWav.Length];
			
			int i = 0;
			foreach (var Wav in aWav){
				Result[i++] = ValueToPcm(Wav);
			}
			
			return Result;
		}
		
		
		
		public static byte[] PcmToCmd(ushort Runup, sbyte[] aPcmA, sbyte[] aPcmB, out int TotalSamples)
		{
			TotalSamples = 0;
			
			var Result = new List<byte>();
			
			{	// Setup
				Result.Add(0x52); Result.Add(0x30); Result.Add(0x00);// ch1.DT1 & MT1
				Result.Add(0x52); Result.Add(0x38); Result.Add(0x00);// ch1.DT2 & MT2
				Result.Add(0x52); Result.Add(0x34); Result.Add(0x00);// ch1.DT3 & MT3
				Result.Add(0x52); Result.Add(0x3c); Result.Add(0x00);// ch1.DT4 & MT4
				Result.Add(0x52); Result.Add(0x40); Result.Add(0x7f);// ch1.TL1
				Result.Add(0x52); Result.Add(0x48); Result.Add(0x7f);// ch1.TL2
				Result.Add(0x52); Result.Add(0x44); Result.Add(0x7f);// ch1.TL3
				Result.Add(0x52); Result.Add(0x4c); Result.Add(0x7f);// ch1.TL4
				Result.Add(0x52); Result.Add(0x50); Result.Add(0x1f);// ch1.KS1 & AR1
				Result.Add(0x52); Result.Add(0x58); Result.Add(0x1f);// ch1.KS2 & AR2
				Result.Add(0x52); Result.Add(0x54); Result.Add(0x1f);// ch1.KS3 & AR3
				Result.Add(0x52); Result.Add(0x5c); Result.Add(0x1f);// ch1.KS4 & AR4
				Result.Add(0x52); Result.Add(0x60); Result.Add(0x00);// ch1.AM1 & DR1
				Result.Add(0x52); Result.Add(0x68); Result.Add(0x00);// ch1.AM2 & DR2
				Result.Add(0x52); Result.Add(0x64); Result.Add(0x00);// ch1.AM3 & DR3
				Result.Add(0x52); Result.Add(0x6c); Result.Add(0x00);// ch1.AM4 & DR4
				Result.Add(0x52); Result.Add(0x70); Result.Add(0x00);// ch1.SR1
				Result.Add(0x52); Result.Add(0x78); Result.Add(0x00);// ch1.SR2
				Result.Add(0x52); Result.Add(0x74); Result.Add(0x00);// ch1.SR3
				Result.Add(0x52); Result.Add(0x7c); Result.Add(0x00);// ch1.SR4
				Result.Add(0x52); Result.Add(0x80); Result.Add(0x0f);// ch1.SL1 & RR1
				Result.Add(0x52); Result.Add(0x88); Result.Add(0x0f);// ch1.SL2 & RR2
				Result.Add(0x52); Result.Add(0x84); Result.Add(0x0f);// ch1.SL3 & RR3
				Result.Add(0x52); Result.Add(0x8c); Result.Add(0x0f);// ch1.SL4 & RR4
				Result.Add(0x52); Result.Add(0x90); Result.Add(0x00);// ch1.SSG-EG1
				Result.Add(0x52); Result.Add(0x98); Result.Add(0x00);// ch1.SSG-EG2
				Result.Add(0x52); Result.Add(0x94); Result.Add(0x00);// ch1.SSG-EG3
				Result.Add(0x52); Result.Add(0x9c); Result.Add(0x00);// ch1.SSG-EG4
				Result.Add(0x52); Result.Add(0xa4); Result.Add(0x00);// ch1.Block & F-NumberH
				Result.Add(0x52); Result.Add(0xa0); Result.Add(0x00);// ch1.F-NumberL
				Result.Add(0x52); Result.Add(0xb0); Result.Add(0x07);// ch1.FB & ALG
				Result.Add(0x52); Result.Add(0xb4); Result.Add(0xc0);// ch1.LR & AMS & PMS
				Result.Add(0x52); Result.Add(0x28); Result.Add(0xf0);// ch1.KeyOn
				
				{	// Phase adjustment
					Result.Add(0x52); Result.Add(0xa4); Result.Add(0x30);// ch1.Block & F-NumberH
					Result.Add(0x52); Result.Add(0xa0); Result.Add(0x01);// ch1.F-NumberL
					
					Result.Add(0x52); Result.Add(0x30); Result.Add(0x7f);// ch1.DT1 & MT1
					Result.Add(0x52); Result.Add(0x38); Result.Add(0x3f);// ch1.DT2 & MT2
					Result.Add(0x52); Result.Add(0x34); Result.Add(0x7f);// ch1.DT3 & MT3
					Result.Add(0x52); Result.Add(0x3c); Result.Add(0x3f);// ch1.DT4 & MT4
					
					{	// 
						TotalSamples += Runup;
						
						Result.Add(0x61);
						Result.Add((byte)((Runup >> 0) & 0xff));
						Result.Add((byte)((Runup >> 8) & 0xff));
					}
					
					Result.Add(0x52); Result.Add(0xa4); Result.Add(0x00);// ch1.Block & F-NumberH
					Result.Add(0x52); Result.Add(0xa0); Result.Add(0x01);// ch1.F-NumberL
					
					Result.Add(0x52); Result.Add(0x30); Result.Add(0x00);// ch1.DT1 & MT1
					Result.Add(0x52); Result.Add(0x38); Result.Add(0x00);// ch1.DT2 & MT2
					Result.Add(0x52); Result.Add(0x34); Result.Add(0x00);// ch1.DT3 & MT3
					Result.Add(0x52); Result.Add(0x3c); Result.Add(0x00);// ch1.DT4 & MT4
					
					Result.Add(0x52); Result.Add(0xa4); Result.Add(0x00);// ch1.Block & F-NumberH
					Result.Add(0x52); Result.Add(0xa0); Result.Add(0x00);// ch1.F-NumberL
				}
			}
			
			{	// 
				const float PcmFreq = 16000f;
				const float VgmFreq = 44100f;
				const float PcmTick = 1f / PcmFreq;
				const float VgmTick = 1f / VgmFreq;
				
				var Length = (aPcmA.Length > aPcmB.Length)? aPcmA.Length: aPcmB.Length;
				var Duration = Length / PcmFreq;
				var VgmStep = 0f;
				int Wait = 0;
				int iPcmA = 0;
				int iPcmB = 0;
				
				for (float duration = 0f; duration < Duration; duration += VgmTick){
					TotalSamples++;
					
					Wait++;
					VgmStep += VgmTick;
					if (VgmStep >= PcmTick){
						VgmStep -= PcmTick;
						
						{	// Wait
							switch (Wait){
								case <= 0x10:{
									Result.Add((byte)(0x70 + (Wait - 1)));
									break;
								}
								case 735:{
									Result.Add(0x62);
									break;
								}
								case 882:{
									Result.Add(0x63);
									break;
								}
								default:{
									Result.Add(0x61);
									Result.Add((byte)((Wait >> 0) & 0xff));
									Result.Add((byte)((Wait >> 8) & 0xff));
									break;
								}
							}
						}
						
						{	// PCM
							var PcmA = ReadPcm(aPcmA, iPcmA++);
							var PcmB = ReadPcm(aPcmB, iPcmB++);
							var TlA = PcmToTl(PcmA);
							var TlB = PcmToTl(PcmB);
							
							if (PcmA != null){
								// ch1.TL1
								Result.Add(0x52);
								Result.Add(0x40);
								Result.Add((byte)((PcmA >= 0)? TlA: 0x7f));
								
								// ch1.TL2
								Result.Add(0x52);
								Result.Add(0x48);
								Result.Add((byte)((PcmA < 0)? TlA: 0x7f));
							}
							
							if (PcmB != null){
								// ch1.TL3
								Result.Add(0x52);
								Result.Add(0x44);
								Result.Add((byte)((PcmB >= 0)? TlB: 0x7f));
								
								// ch1.TL4
								Result.Add(0x52);
								Result.Add(0x4c);
								Result.Add((byte)((PcmB < 0)? TlB: 0x7f));
							}
						}
						
						Wait = 0;
					}
				}
				
				// EOF
				Result.Add(0x66);
			}
			return Result.ToArray();
		}
		
		
		
		public static byte[] CmdToVgm(byte[] aCmd, int TotalSamples)
		{
			if (aCmd == null) throw new ArgumentNullException(nameof(aCmd));
			if (TotalSamples < 0) throw new ArgumentOutOfRangeException(nameof(TotalSamples));
			
			const int HeaderSize = 0x40;
			const int VgmVersion = 0x00000150;
			
			var HasEndCommand = (aCmd.Length > 0 && aCmd[aCmd.Length - 1] == 0x66);
			
			var sCmd = aCmd.Length + ((HasEndCommand)? 0: 1);
			
			byte[] Result = new byte[HeaderSize + sCmd];
			
			// VGM Header
			// 0x00: "Vgm "
			Result[0] = (byte)'V';
			Result[1] = (byte)'g';
			Result[2] = (byte)'m';
			Result[3] = (byte)' ';
			
			// 0x04: EOF Offset (FileSize - 4)
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x04), (uint)(Result.Length - 4));
			
			// 0x08: VGM Version (1.50)
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x08), VgmVersion);
			
			// 0x0C: SN76489 Clock
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x0c), 0);
			
			// 0x2C: YM2612 Clock
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x2c), 7670454);
			
			// 0x18: Total Samples
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x18), (uint)TotalSamples);
			
			// 0x34: VGM Data Offset
			// 0x34 + 0x0C = 0x40
			BinaryPrimitives.WriteUInt32LittleEndian(Result.AsSpan(0x34), 0x0c);
			
			// 0x40: VGM Commands
			Array.Copy(aCmd, 0, Result, HeaderSize, aCmd.Length);
			
			// 0x66: End of Sound Data
			if (!HasEndCommand) Result[Result.Length - 1] = 0x66;
			
			return Result;
		}
		
		
		
		static sbyte ValueToPcm(float Value)
		{
			var Sign = Math.Sign(Value);
			var dB = ValueToDb(Math.Abs(Value));
			var Tl = TlMax - (int)MathF.Floor(dB / TlStep);
			var Result = Math.Max(Tl, 0);
			return (sbyte)((Sign >= 0)? Result: -Result);
		}
		
		
		
		static sbyte? ReadPcm(sbyte[] aPcm, int iPcm)
			=> (iPcm < aPcm.Length)? aPcm[iPcm]: null;
		
		static byte PcmToTl(sbyte? Pcm)
			=> (byte)(TlMax - Math.Abs(Pcm ?? 0));
		
		
		
		static float DbToValue(float dB)
			=> (float.IsNegativeInfinity(dB))? 0f: MathF.Pow(10f, dB / 20f);
		
		static float ValueToDb(float Value)
			=> (Value <= 0f)? float.NegativeInfinity: MathF.Log10(Value) * 20f;
		
		
		
		static void clog(string Text) => Debug.WriteLine(Text);
	}
}
