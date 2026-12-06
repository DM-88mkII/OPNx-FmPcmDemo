


namespace FmPcm
{
	internal class Program
	{
		static void Main(string[] args)
		{
			ushort Runup = 900;
			if (args.Length > 0) ushort.TryParse(args[0], out Runup);
			var WavA = new WavReader("16KHz32bitFloatMonoA.wav");
			var WavB = new WavReader("16KHz32bitFloatMonoB.wav");
			var aPcmA = Converter.WavToPcm(WavA.Samples);
			var aPcmB = Converter.WavToPcm(WavB.Samples);
			var aCmd = Converter.PcmToCmd(Runup, aPcmA, aPcmB, out var TotalSamples);
			var aVgm = Converter.CmdToVgm(aCmd, TotalSamples);
			System.IO.File.WriteAllBytes("FmPcmDemo.vgm", aVgm);
			clog($"=== Completed ===");
		}
		
		
		
		public static void clog(string Text) => Console.WriteLine(Text);
	}
}
