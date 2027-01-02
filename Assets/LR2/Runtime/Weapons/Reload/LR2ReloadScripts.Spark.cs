namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Spark = @"
reload SPARK-9 ARC
variations 3
pivot 0 -3 -6
part mag Magazine pivot 0 -4 2.4
part breaker Breaker pivot -3.2 3.2 -2.2
box mag -1.9 -13.4 -0.3  1.9 -4 5.1

grip grab  on mag at -1.8 -10.4 1.2   fingers 0.10 0.38 0.92   palm 1 0.05 0       wrap gap -0.5 thumbat 0.95 40
grip tear  on mag at -1.8 -9.4 0.9    fingers 0.12 0.25 0.96   palm 1 0.1 0        wrap gap -0.5 thumbat 0.95 40
grip heel  on mag at 0 -13.5 2.2      fingers 0.55 0.15 0.82   palm -0.1 1 0.05    flat
grip knob  on breaker at -5.2 3.4 3.0    fingers 0.45 0.25 0.86   palm 0.88 -0.20 -0.42    hook curl 66 88 55 thumbat 2 0
grip pouch body   at -18 -38 -5       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
box breaker -6.2 2.4 2.4  -3.0 4.0 4.1
hold grab

empty
gun 0     0 0 0       0 0 0
gun .045  0.5 -1.3 0    -3 1 7
gun .105  0.5 6 8       13 2 -26
@ab gun .16   0.3 7.6 8.5     19 3 -36
@c gun .15   -0.3 8.3 7.5     21 -1 -47
gun .24   1.5 4.4 9     9 2 -26
@ac gun .35   0.2 7.6 8     20 5 -37
@b gun .34   0.8 6.2 8.6     15 4 -30
gun .44   0.5 6.8 8.3    17 4 -33
gun .52   0.2 7.6 8     19 4 -35
gun .62   0.5 5.8 8.5    13 5 -28
gun .74   1.5 2.0 9    4 8 -14
gun .85   1.5 1.6 9    3 8 -12
gun .93   0.3 1.2 4     2 3 -6
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .008 rest
left .095 out+.030 tear arc -2 -1 0
left .235 .245 pouch open .3
left .247 in+.02 grab
@c left .61 .617 heel arc -2 -5 0 open .1
@c left .642 .655 heel hit arc 0 -4.5 0 open .1
left .80 bolt+.02 knob arc -3 -2 0
left 1 1 rest arc -3 -1 0
mag out-.04 0 0 0     0 0 0 stop
mag out-.008 0 -0.7 0   0 -28 0
mag out+.004 0 -2.2 0   1 -30 0
mag out+.030 -3.5 -9.5 -1   14 -20 14
mag .243 -19 -35 -4    -35 0 25 jump body
mag .25  -19 -35 -4    -35 0 25 body
mag .345 -8 -14 -1     16 -20 20
mag .43  -1.6 -9 -0.4   9 -30 5
mag .475 0 -3 0        2 -30 0
mag .498 0 -0.9 0      0 -30 0 stop
mag in   0 0 0         0 0 0 hit
@ab drop mag out+.030 -1.5 -1.7 0.1
@c drop mag out+.030 -2.6 -1.0 0.3
show mag .246
breaker out-.004 0 0 0   0 0 0 stop
breaker out+.016 0 0 0   92 0 0
breaker out+.045 0 0 0   74 0 0
breaker out+.075 0 0 0   80 0 0 stop
breaker .815 0 0 0      80 0 0 stop
breaker .84 0 0 0      86 0 0 stop
breaker bolt 0 0 0       0 0 0 hit
knock out 0 -0.3 0     -1.5 0 -3
knock .492 0 0.5 0     1 0 1 7
knock in 0 0.6 -0.2    2 2.5 3 5.5
@c knock .643 0 1.0 0 2.4 0 2 6
knock bolt 0.3 -0.9 0.3   -3 1 3 5
jolt in .15
jolt bolt .25

tac
gun 0     0 0 0       0 0 0
gun .07   0.5 -0.9 0   -2 1 5
gun .20   0.5 5.8 8     13 2 -26
@a gun .30   0.3 7.4 8     18 3 -35
@b gun .30   -0.3 8.2 7.4     20 -1 -46
@c gun .30   0.8 8.1 7.6     26 1 -30
gun .42   1.2 4.8 9    9 2 -25
gun .58   0.3 7 8     17 4 -33
gun .76   0.2 7.6 7.8   19 4 -35
gun .87   0.2 5 5.5   12 3 -22
gun 1     0 0 0       0 0 0 stop
right 0 1 rest
left 0 .01 rest
left .19 out+.055 tear arc -2 -1 0
left .45 .46 pouch open .3
left .465 in+.03 grab
left 1 1 rest arc -3 0 0
mag out-.07 0 0 0     0 0 0 stop
mag out-.015 0 -0.7 0   0 -28 0
mag out+.01 0 -2.5 0   1 -30 0
mag out+.055 -3.5 -9.5 -1   14 -20 14
mag .455 -19 -35 -4    -35 0 25 jump body
mag .465 -19 -35 -4    -35 0 25 body
mag .595 -7 -12 -1     16 -20 18
mag .69  -1 -5 -0.3    6 -30 3
mag .745 0 -0.9 0      0 -30 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.055 -1.5 -1.7 0.1
@b drop mag out+.055 -2.6 -1.0 0.3
show mag .46
knock out 0 -0.3 0     -1.5 0 -3
knock .74 0 0.6 0      1.4 0 1 7
knock in 0 0.6 -0.2    2 2.5 3 5.5
jolt in .18
";
    }
}
