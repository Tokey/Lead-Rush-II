namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Helion = @"
reload HELION LR-4
variations 3
pivot 0 -3 -6
part mag Magazine pivot 0 -4 7.2
part flap CoolFlap pivot -3.1 0.9 0
box mag -2.1 -14.2 3.3  2.1 -5 11.1

grip grab  on mag at -2.1 -10.8 5.6   fingers 0.10 0.38 0.92   palm 1 0.05 0       wrap
grip tear  on mag at -2.1 -9.8 5.2    fingers 0.12 0.25 0.96   palm 1 0.1 0        wrap
grip heel  on mag at 0 -14.3 7        fingers 0.55 0.15 0.82   palm -0.1 1 0.05    flat curl 22 32 20
grip press on flap at -3.8 2.4 -1.0    fingers 0.45 0.35 0.82   palm 0.90 -0.40 0      flat curl 40 52 32 thumbat 0.1 25
grip pouch body   at -19 -38 -5       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
gun 0     0 0 0       0 0 0
gun .045  0.5 -1.3 0    -3 1 7
gun .105  -2 7 6       14 2 -28
@ab gun .16   -2.3 8.6 6   20 3 -38
@c gun .15   -2.8 9.4 5.2   22 -1 -50     # whipped over: the cell flies
gun .24   -1 5.6 7     10 2 -28
@ac gun .35   -2.5 8.8 5.4   21 5 -40
@b gun .34   -1.6 7.4 6   15 4 -33
gun .44   -2.2 8 5.8    18 4 -36
gun .52   -2.4 8.6 5.6   20 4 -38
gun .62   -2 7.2 6    15 4 -33
gun .72   -2.4 6.8 6.4   12 6 -27
gun .84   -2.6 6.8 6.2   11 7 -24
gun .92   -1.2 4 3.5   6 3 -12
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .008 rest
left .095 out+.030 tear arc -2 -1 0
left .235 .245 pouch open .3
left .247 in+.02 grab
@ab left .61 .617 heel arc -2 -5 0 open .1
@ab left .642 .655 heel hit arc 0 -4.5 0 open .1
left .72 .775 grab arc -3 0 0
left bolt-.012 bolt+.012 press hit arc -4 -1 0
left .965 1 rest arc -3 -1 0
mag out-.04 0 0 0     0 0 0 stop
mag out-.008 0 -0.7 0   0 28 0
mag out+.004 0 -2.2 0   1 30 0
mag out+.030 -3.5 -9.5 -1   14 26 14
mag .243 -19 -35 -4    -35 0 25 jump body
mag .25  -19 -35 -4    -35 0 25 body
mag .345 -8 -14 -1     16 20 20
mag .43  -1.6 -9 -0.4   9 30 5
mag .475 0 -3 0        2 30 0
mag .498 0 -0.9 0      0 30 0 stop
mag in   0 0 0         0 0 0 hit
@ab drop mag out+.030 -1.5 -1.7 0.1
@c drop mag out+.030 -2.6 -1.0 0.3
show mag .246
flap out-.01 0 0 0    0 0 0 stop
flap out+.02 0 0 0    0 0 118
flap out+.05 0 0 0    0 0 100
flap out+.08 0 0 0    0 0 106 stop
flap .79 0 0 0       0 0 106 stop
flap .835 0 0 0      0 0 84
flap bolt 0 0 0       0 0 0 hit
knock out 0 -0.3 0     -1.5 0 -3
knock .492 0 0.5 0     1 0 1 7
knock in 0 0.6 -0.2    2 -2.5 3 5.5
@ab knock .643 0 1.0 0 2.4 0 2 6
knock bolt 1.1 0.1 0   0.8 3 5 5
jolt in .15
jolt bolt .25

tac
gun 0     0 0 0       0 0 0
gun .07   0.5 -0.9 0   -2 1 5
gun .20   -1.8 6.6 6.2   14 2 -28
@a gun .30   -2.2 8.2 5.8   19 3 -37
@b gun .30   -2.8 9 5   21 -1 -49
@c gun .30   -1.6 9 5.4   27 1 -32
gun .42   -1 5.8 6.8   10 2 -27
gun .58   -2.2 8 5.8   18 4 -36
gun .76   -2.3 8.5 5.6   20 4 -37
gun .87   -1.8 6 4.8   13 3 -24
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .19 out+.055 tear arc -2 -1 0
left .45 .46 pouch open .3
left .465 in+.03 grab
left 1 1 rest arc -3 0 0
mag out-.07 0 0 0     0 0 0 stop
mag out-.015 0 -0.7 0   0 28 0
mag out+.01 0 -2.5 0   1 30 0
mag out+.055 -3.5 -9.5 -1   14 26 14
mag .455 -19 -35 -4    -35 0 25 jump body
mag .465 -19 -35 -4    -35 0 25 body
mag .595 -7 -12 -1     16 20 18
mag .69  -1 -5 -0.3    6 30 3
mag .745 0 -0.9 0      0 30 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.055 -1.5 -1.7 0.1
@b drop mag out+.055 -2.6 -1.0 0.3
show mag .46
knock out 0 -0.3 0     -1.5 0 -3
knock .74 0 0.6 0      1.4 0 1 7
knock in 0 0.6 -0.2    2 -2.5 3 5.5
jolt in .18
";
    }
}
