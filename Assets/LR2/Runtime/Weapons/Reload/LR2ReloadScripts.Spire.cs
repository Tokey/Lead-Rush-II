namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Spire = @"
reload SPIRE KR-1
variations 3
pivot 0 -4 -14
part mag Magazine pivot 0 -3 1.2
part lever ChargeLever
box mag -1.75 -9.9 -3.9  1.75 -3.6 6.3

grip grab  on mag at -1.7 -9.8 -0.8   fingers 0.10 0.35 0.93   palm 1 0.05 0       wrap gap -0.5 thumbat 0.95 40
grip tear  on mag at -1.7 -9.0 -0.8   fingers 0.12 0.25 0.96   palm 1 0.1 0        wrap gap -0.5 thumbat 0.95 40
grip heel  on mag at 0 -10 1          fingers 0.55 0.15 0.82   palm -0.1 1 0.05    flat
grip pouch body   at -20 -34 -8       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
grip pull  on lever right at 5.4 0.6 8.0   fingers -0.30 0.85 0.43   palm -0.85 -0.45 0.28  wrap thumbat 0.95 40
hold grab

empty
gun 0     0 0 0       0 0 0
gun .045  0 -1.5 -0.5   -3 1 5
gun .11   -5 8 -2     13 3 -28
@ab gun .16   -5.6 10.5 -3   19 4 -38
@c gun .155   -6.2 11.3 -3.6   21 0 -48
gun .24   -4.5 7 -2     9 3 -28
@ac gun .35   -5.6 11 -3    20 5 -40
@b gun .34   -5 9.4 -2.4    15 4 -33
gun .44   -5.2 10 -2.6    17 5 -36
gun .52   -5.5 11 -3    20 5 -39
gun .60   -4.5 8.5 -4    12 2 -16
gun .69   -1 5.5 1 6 -17 13
gun .80   -2.2 6 1 9 -22 22
gun .865   -1.6 5.8 0.6 8 -21 21
gun .93   -3.4 5.5 -2     5 -8 12
gun 1     0 0 0       0 0 0 stop
left 0 .008 rest
left .098 out+.025 tear arc -2 -1 0
left .235 .245 pouch open .3
left .247 in+.02 grab
@b left .595 .60 heel arc -2 -5 0 open .1
@b left .615 .63 heel hit arc 0 -4.5 0 open .1
@b left .68 .90 grab arc -2 0 0
@ac left .575 .90 grab
left .985 1 rest arc -3 -1 0
right 0 .60 rest
right .70 .862 pull arc 5 2 0
right .94 1 rest arc 4 1 0
elbow right .62 0 0 0
elbow right .72 10 -28 -6
elbow right .87 10 -28 -6
elbow right .97 0 0 0
mag out-.014 0 0 0     0 0 0 stop
mag out+.004 0 -2.5 0   2 0 0
mag out+.025 -4 -9 -1   12 0 14
mag .243 -19 -33 -6    -35 0 25 jump body
mag .25  -19 -33 -6    -35 0 25 body
mag .345 -8 -13 -1     14 0 20
mag .43  -1.6 -7.5 -0.5   8 0 5
mag .475 0 -3.6 -0.1    4 0 1
mag .50  0 -2.6 0      1 0 0 stop
mag in   0 0 0        0 0 0 hit
@ab drop mag out+.025 -1.5 -1.6 0
@c drop mag out+.025 -2.5 -0.9 0.3
show mag .246
lever .705 0 0 0     0 0 0 stop
lever .80  0 0 -8    0 0 0
lever .835 0 0 -9    0 0 0 stop
lever .862 0 0 -9    0 0 0 stop
lever bolt 0 0 0     0 0 0 hit
knock out 0 -0.4 0     -1.5 0 -3
knock .492 0 0.4 0     1 0 1 7
knock in 0 1.2 -0.2    3 -1 3 4.5
@b knock .616 0 0.9 0  2.2 0 2 5
knock bolt 0 0.2 1.5   -2.2 1 -3 4.5
jolt in .18
jolt bolt .25

tac
gun 0     0 0 0       0 0 0
gun .07   0 -1.4 -0.5   -3 1 4
gun .18   -5 8 -2     12 3 -27
@a gun .25   -5.5 10 -3    18 4 -37
@b gun .25   -6.2 10.8 -3.6    20 0 -47
@c gun .25   -5 11 -3.4    26 2 -32
gun .36   -4.5 7.5 -2    10 3 -28
gun .55   -5.5 10.5 -3   18 5 -38
gun .72   -5.4 11 -3    20 5 -39
gun .84   -4.5 9.5 -3   16 4 -33
gun .92   -2.2 4.5 -1.4   7 2 -14
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .165 out+.045 tear arc -2 -1 0
left .41 .425 pouch open .3
left .43 in+.03 grab
left 1 1 rest arc -3 0 0
mag out-.025 0 0 0     0 0 0 stop
mag out+.01 0 -2.5 0   2 0 0
mag out+.045 -4 -9 -1  12 0 14
mag .42  -19 -33 -6    -35 0 25 jump body
mag .43  -19 -33 -6    -35 0 25 body
mag .575 -7 -12 -1     14 0 18
mag .69  -1 -6 -0.4    6 0 3
mag .76  0 -2.6 0      1 0 0 stop
mag in   0 0 0        0 0 0 hit
@ac drop mag out+.045 -1.5 -1.6 0
@b drop mag out+.045 -2.5 -0.9 0.3
show mag .426
knock out 0 -0.4 0     -1.5 0 -3
knock .75 0 0.4 0      1 0 1 7
knock in 0 1.2 -0.2    3 -1 3 4.5
jolt in .2
";
    }
}
