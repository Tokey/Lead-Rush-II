namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Gravel = @"
reload GRAVEL 12
variations 3
pivot 0 -3 -10
part mag Mag pivot 0 -3.8 4.8          # the front lip, about which it is rocked
part bolt Moving
box mag -2 -17 -3.2  2 -5 5.2

grip grab  on mag at -2.05 -11.5 0.4  fingers 0.05 0.35 0.93   palm 1 0.05 0       wrap
grip lever on mag at -2.05 -9.5 -0.6  fingers 0.10 0.45 0.89   palm 1 0.05 0       wrap
grip slap  on mag at -0.5 -17.1 2     fingers 0.60 0.15 0.79   palm -0.1 1 0.05    flat curl 22 34 22 thumbat 2 0
grip rack  on bolt at 4.6 1.1 1.7     fingers 0.75 -0.35 0.40  palm -0.35 0 -0.9   hook curl 68 88 55 thumbat 2 0
grip wrist on bolt at 4.2 1.4 1.7     fingers 0.85 0.10 0.25   palm -0.25 -0.25 -0.9  hook curl 68 88 55 thumbat 2 0
grip over  on gun at 5.4 2.6 5        fingers 0.80 -0.25 0.50  palm -0.35 -0.45 -0.8  hook curl 42 56 34 thumbat 2 0   # half closed above the cover, on the way to the handle
grip off   on gun at 6.4 1.6 -6.0     fingers 0.72 0.05 0.62   palm -0.45 -0.45 -0.75 hook curl 40 54 34 thumbat 2 0   # the handle has slipped out of the fingers
grip pouch body   at -19 -35 -9       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
gun 0     0 0 0         0 0 0
gun .035  0.5 -1.3 0    -3 1 6
gun .09   -1.2 7 6      12 3 -24
gun .125  -1.5 7.6 5.6  10 4 -30
gun .16   -2.2 8.6 5    22 2 -42       # the muzzle follows the magazine up
gun .21   -1.2 7 6.4    14 3 -30
gun .27   -0.8 5.4 7.4  8 3 -24
gun .345  -1.6 8.4 5.6  18 5 -36
gun .41   -1.4 7.6 6.2  9 5 -32        # the front lip is hooked: the muzzle goes down onto it
gun .46   -1.5 7.9 6    12 5 -33
gun .50   -1.6 8.4 5.6  20 3 -36
gun .58   -1.2 7.4 6    14 4 -30
gun .65  -4.5 1 4 6 -2 28
gun .70  -5.5 0.2 3.4 5 -3 38
gun .765  -6.2 3.4 1 10 -5 43
gun .83  -5.4 4.2 3.4 4 -2 38
@ab gun .87   -5.0 5.4 4.5  2 -1 24    # a look into the chamber
@ab gun .905  -4.4 4.8 4.2  1 -1 20
@c gun .89   -3.5 2.6 2.6  2 -1 12
gun 1     0 0 0         0 0 0   stop
right 0 1 rest
elbow left .60 0 0 0
elbow left .70 -4 -10 0
elbow left .90 -4 -10 0
elbow left .98 0 0 0
left 0 .004 rest
left .085 out+.03 lever arc -2 -1 0
left .205 .212 pouch open .15
left .215 in+.014 grab
left .530 .535 slap arc -2 -6 0 open 0
left .552 .558 slap hit arc 0 -5 0 open 0
@b left .574 .578 slap arc 0 -3.5 0 open 0
@b left .594 .600 slap hit open 0
left .645 .648 over arc -4 1 2 via open 0
@ac left .70 bolt-.014 rack arc 0 1 1 open 0
@b left .705 bolt-.014 wrist arc 0 1 1 open 0
left bolt+.022 bolt+.026 off arc 0 1 -1 open 0
left bolt+.12 1 rest arc -3 0 0
mag out-.032 0 0 0      0 0 0 stop
mag out-.008 0 0 0      12 0 0
mag out+.008 0 -1.2 0.6 24 0 0
mag out+.03 -5 -6.5 3   38 0 14
mag .209 -17.4 -24.2 -4.2  -42 0 18 jump body
mag .216 -17.4 -24.2 -4.2  -42 0 18 body
mag .285 -9 -13 0       30 0 22
mag .35  -4.5 -7 1.6    28 0 12
mag .405 0 -0.9 0.5     26 0 0  stop
mag .425 0 -0.1 0       24 0 0
mag .455 0 0 0          21 0 0 stop
mag in   0 0 0          0 0 0 hit
drop mag out+.03 -1.7 -1.5 0.9
show mag .212
bolt .70 0 0 0          0 0 0 stop
bolt bolt-.026 0 0 -6.5 0 0 0 stop
bolt bolt-.010 0 0 -6.5 0 0 0 stop
bolt bolt+.003 0 0 0    0 0 0 hit
knock out 0.3 0.2 0     -3 0 -3 5
knock .41 0 0.5 -0.3    1.5 0 1 7
knock in 0 1.0 -0.6     -5 0 3 4.6
knock .554 0 1.5 0      3 0 2.5 5
@b knock .597 0 1.2 0   2.5 0 2 5
knock bolt-.028 0 0 -1.2 2 -1 0 6
knock bolt -0.6 0.2 2.2 -4 1.8 -4 4.4
jolt in .25
jolt .554 .15
jolt bolt .3

tac
gun 0     0 0 0         0 0 0
gun .06   0.5 -1.2 0    -3 1 6
gun .15   -1.2 7.2 6    12 3 -26
gun .215  -1.5 7.6 5.6  9 4 -31
gun .28   -2.0 8.4 5.2  20 2 -39
gun .38   -0.8 5.8 7.2  9 3 -25
gun .50   -1.6 8.4 5.6  18 5 -36
gun .60   -1.4 7.6 6.2  8 5 -32
gun .74   -1.5 7.9 6    11 5 -33
gun .83   -1.6 8.6 5.6  20 3 -36
gun .91   -0.9 5.0 3.6  9 2 -18
gun 1     0 0 0         0 0 0 stop
right 0 1 rest
left 0 .005 rest
@ac left .15 out+.045 lever arc -2 -1 0
@b left .15 out+.045 lever arc -3 -3 0
left .375 .385 pouch open .15
left .39 in+.018 grab
@ab left .872 .882 slap hit arc -1 -5 0 open 0
left 1 1 rest arc -3 0 0 open .05
mag out-.055 0 0 0      0 0 0 stop
mag out-.012 0 0 0      12 0 0
mag out+.012 0 -1.2 0.6 24 0 0
mag out+.045 -5 -6.5 3  38 0 14
mag .38 -17.4 -24.2 -4.2  -42 0 18 jump body
mag .392 -17.4 -24.2 -4.2  -42 0 18 body
mag .485 -9 -13 0       30 0 22
mag .555 -4 -6.5 1.6    28 0 11
mag .625 0 -0.9 0.5     26 0 0  stop
mag .655 0 -0.1 0       24 0 0
mag .74  0 0 0          21 0 0 stop
mag in   0 0 0          0 0 0 hit
drop mag out+.045 -1.6 -1.5 0.9
show mag .387
knock out 0.3 0.2 0     -3 0 -3 5
knock .63 0 0.5 -0.3    1.5 0 1 7
knock in 0 1.0 -0.6     -5 0 3 4.6
@ab knock .875 0 1.3 0  2.6 0 2 6
jolt in .25
";
    }
}
