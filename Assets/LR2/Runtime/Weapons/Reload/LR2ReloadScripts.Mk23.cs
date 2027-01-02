namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Mk23 = @"
reload MK23
overclip
variations 3
pivot 0 -1 -1
part mag Mag pivot 0 -1 0
box mag -1.1 -7.3 -3.2  1.1 -3.5 1.6
box mag -1.0 -3.5 -2.4  1.0 0 2.4
box mag -1.0 0 -1.4  1.0 4.6 3.3

# the magazine lies in the fingers from the front, forefinger up along it; the last bit is pushed home with the heel of the hand
grip grab  on mag at -0.5 -3.6 1.9    fingers 0.80 0.55 0.10   palm 0.15 0.10 -0.95  wrap
grip push  on mag at -0.2 -7.3 -1.2   fingers 0.55 0.45 0.70   palm 0.05 0.95 0.25   flat curl 40 56 34 thumbat 2 0
grip slide on gun at -0.4 7.0 -1.2    fingers 0.76 -0.22 0.60  palm 0.04 -1 0.0      relaxed curl 66 84 50 thumbat 0.7 35
grip thumbs on gun at -1.9 3.9 2.6    fingers 0.25 0.30 0.90   palm 0.95 0.0 -0.1    thumb
grip fly   on gun at -6 3.5 3          fingers 0.50 0.15 0.85   palm 0.7 -0.5 0         relaxed curl 34 46 26 thumbat 0.55 25
grip under body   at -5.0 -17.0 4.5   fingers 0.55 0.35 0.75   palm 0.2 0.9 -0.2     relaxed
grip pouch body   at -16 -32 -9   fingers 0.58 0.11 0.81   palm 0.06 0.98 -0.18   relaxed
hold grab

empty
clip .02 1
clip .08 0
gun 0 0 0 0 0 0 0
gun .035 0.2 -0.8 0 -3 0 3
@ac gun .10 2 8.8 3.0 24 3 -41
@ac gun .15 1.6 9.6 2.6 30 5 -52
@b gun .10 2.4 9.6 3.0 32 6 -58
@b gun .15 -0.4 7.0 2.4 20 -4 -14# flicked: the empty one is thrown out to the left
gun .22 2.2 8.4 3.2 22 5 -48
gun .30 2.4 7.6 3.6 18 5 -44
gun .40 1.7 9 2.8 25 7 -58
gun .48 1.9 8.6 2.9 23 7 -55
gun .55 1.6 9.2 2.7 26 7 -58
gun .63 0.0 3.6 1.8 12 1 -14
gun .70 -0.4 1.8 6.5 7 -3 12
gun .76 -0.3 1.5 10 4 -2 10
gun .84 -0.3 1.4 7 5 -1 7
gun .92 0 0.8 0 1 0 1
gun 1 0 0 0 0 0 0 stop
right 0 1 rest
elbow left .18 0 0 0
elbow left .30 -3 -9 0
elbow left .50 -3 -9 0
elbow left .62 0 0 0
elbow left .72 -4 -8 0
elbow left .82 -4 -8 0
elbow left .93 0 0 0
left 0 .008 rest
left out-.005 out under via arc -3 -2 0 open .2
left .255 .265 pouch open .3
left .275 .47 grab
left in-.022 in+.014 push hit arc -2 -3 0 open .2
@b left .578 .584 push hit arc 0 -4 0 open .1
@b left .712 bolt-.03 slide arc -4 4 0 open .6
@ac left .69 bolt-.012 thumbs arc -4 1 0 open .3
@b left bolt+.012 bolt+.02 fly via
left .945 1 rest arc -3 -1 0
mag out-.045 0 0 0       0 0 0 stop
mag out 0 -3.5 -0.9     0 0 0
mag out+.035 0 -11.5 -2.9   0 0 0
@b mag out+.045 -1.5 -14 -3.2   6 0 14
@ac drop mag out+.04 -0.1 -1.5 -0.3
@b drop mag out+.045 -2.0 -0.9 0.1
mag .262 -16.4 -28.5 -7.0   -75 0 20 jump body
mag .272 -16.4 -28.5 -7.0   -75 0 20 body
mag .355 -9 -14 -3      12 0 20
mag .43  -1.2 -10.6 -2.0  4 0 5
mag .455 0 -9.2 -2.2    0 0 0 stop          # the lips find the well
mag .495 0 -4.2 -1.05   0 0 0
mag in-.02 0 -3.6 -0.9  0 0 0 stop
mag in   0 0 0         0 0 0 hit
show mag .264
knock out 0 -0.3 0     -2 0 -2 6
knock .455 0 0.3 0     1.5 0 1 7
knock in 0 1.2 -0.2    5 -1 4 6
@b knock .58 0 0.8 0   3.5 0 2 7
@ab knock .735 0 -0.3 -1.0 -3 0 2 6
knock bolt-.03 0 0.2 1.4   -6 0 -2 6
jolt in .2
jolt bolt-.03 .25

tac
clip .04 1
clip .16 0
gun 0 0 0 0 0 0 0
gun .06 0.2 -0.6 0 -3 0 3
@ac gun .18 2 8.4 3.0 22 3 -38
@ac gun .26 1.6 9.4 2.6 28 5 -51
@b gun .17 2.4 9.2 3.0 30 6 -55
@b gun .26 -0.2 6.8 2.4 20 -3 -16
gun .38 2.3 8 3.3 20 5 -45
gun .55 1.8 8.9 2.8 24 7 -57
gun .72 1.9 8.6 2.9 23 7 -54
gun .83 1.6 9.1 2.7 25 7 -57
gun .90 1.3 6.6 1.6 13 3 -32
gun 1 0 0 0 0 0 0 stop
right 0 1 rest
left 0 .015 rest
left out-.01 out under via arc -3 -2 0 open .2
left .415 .425 pouch open .3
left .432 .72 grab
left in-.035 in+.03 push hit arc -2 -3 0 open .2
left 1 1 rest arc -3 -1 0
mag out-.06 0 0 0       0 0 0 stop
mag out 0 -3.5 -0.9     0 0 0
mag out+.06 0 -11.5 -2.9   0 0 0
@b mag out+.075 -1.5 -14 -3.2   6 0 14
@ac drop mag out+.07 -0.1 -1.5 -0.3
@b drop mag out+.075 -2.0 -0.9 0.1
mag .42 -16.4 -28.5 -7.0   -75 0 20 jump body
mag .43 -16.4 -28.5 -7.0   -75 0 20 body
mag .56 -8 -13 -3      12 0 18
mag .66 -1 -10.2 -2.0  3 0 4
mag .695 0 -9 -2.15    0 0 0 stop
mag .755 0 -4.2 -1.05   0 0 0
mag in-.033 0 -3.6 -0.9  0 0 0 stop
mag in   0 0 0         0 0 0 hit
show mag .424
knock out 0 -0.3 0     -2 0 -2 6
knock .695 0 0.3 0     1.5 0 1 7
knock in 0 1.2 -0.2    5 -1 4 6
jolt in .2
";
    }
}
