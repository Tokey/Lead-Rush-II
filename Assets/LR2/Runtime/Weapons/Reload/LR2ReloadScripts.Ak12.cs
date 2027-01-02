namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Ak12 = @"
reload AK-12
overclip
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -2.2 2.4              # its front lip: round this it is rocked
part handle Charge
box mag -1.3 -19.5 0.6  1.3 -17 7
box mag -1.3 -17 -0.6  1.3 -14.5 6
box mag -1.3 -14.5 -1.9  1.3 -12 4.9
box mag -1.3 -12 -2.8  1.3 -9.5 4
box mag -1.3 -9.5 -3.7  1.3 -7 3.2
box mag -1.3 -7 -4.5  1.3 -4.5 2.8

grip grab  on mag at -1.5 -13 1.6     fingers 0.10 0.40 0.90   palm 1 0.05 0       wrap
grip tear  on mag at -1.5 -9.5 -0.4    fingers 0.10 0.30 0.95   palm 1 0.1 0        wrap
grip heel  on mag at 0 -19.9 3.5      fingers 0.50 0.35 0.80   palm -0.1 1 0.25    flat
grip chop  on gun at -0.6 -5.6 -5.2   fingers 0.75 0.10 0.65   palm 0.15 0.6 0.9   flat
grip rack  on handle at 4.3 -0.6 7.6   fingers 0.55 0.83 0.10   palm 0.10 0.05 -0.99   hook curl 62 88 58 thumbat 0.95 45
grip under on gun  at -5 -11 5   fingers 0.60 0.75 0.25   palm 0.6 -0.2 -0.75   relaxed curl 40 60 40
grip away  body   at -14 -22 4        fingers 0.35 0.2 0.9     palm 0.9 0.3 0      relaxed
grip pouch body   at -17 -34 -1   fingers 0.30 0.08 0.95   palm 0.88 0.36 -0.31   relaxed
hold grab

empty
clip .02 1
clip .07 0
gun 0      0 0 0   0 0 0
gun .035   0.5 -1.2 0   -3 1 6
gun .085   -0.2 7.4 4.5   16 1 -32
gun .135   -0.5 8.4 4   20 2 -39
gun .19    0.3 6.6 4.6   15 2 -33
gun .27    0.6 4.8 5.4   9 1 -27
gun .36    -0.4 7.6 4.2   19 4 -39
gun .43    -0.2 7.0 4.4   17 4 -37
gun .50    -0.5 7.8 4   21 5 -41
gun .60    -0.2 7.0 4.2   17 3 -35
gun .675    -1.0 5.6 1.8   12 -2 20
gun .76    -3.5 4.2 4.5   14 1 38
gun .86    -3.5 4.5 4.5   15 2 40
gun .93    -2.0 0.8 0.8   5 1 12
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .006 rest
@ac left .085 out+.022 tear arc -2 -1 0
@b left out-.012 out+.006 chop hit arc -3 -2 0 open .1
left .205 .215 pouch open .3
left .222 in+.012 grab
@a left .580 .584 heel hit arc -2 -6 0 open .1
@b left .585 .592 grab
@a left .655 0.685 grab arc -2 0 0
@a left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@a left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@a left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@a left .968 1 rest arc -3 -2 0 open .3
@b left .66 0.690 grab arc -2 0 0
@b left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@b left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@b left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@b left .968 1 rest arc -3 -2 0 open .3
@c left .62 0.650 grab arc -2 0 0
@c left bolt-.12 bolt-.10 under via arc -2 -3 0 open .3
@c left bolt-.065 bolt-.012 rack arc 0 -2 0 open .35
@c left bolt+.012 bolt+.022 under via arc 1 -1 0 open .2
@c left .968 1 rest arc -3 -2 0 open .3
mag out-.012 0 0 0       0 0 0 stop
@ac mag out+.004 0 -0.8 0.6   20 0 0
@ac mag out+.022 -3 -7 2   30 0 10
@b mag out+.012 0 -1.2 1.5   26 0 0
@b mag out+.024 -0.3 -5 5    48 0 4
mag .218 -17.6 -22.1 1.5   -20 20 20 jump body
mag .225 -17.6 -22.1 1.5   -20 20 20 body
mag .295 -10 -14 -1    30 0 26
mag .405 -2 -6.2 0.8   30 0 7
mag .455 0 -1.5 0.5    24 0 0
mag .482 0 -0.5 0.2    21 0 0 stop         # the front lip is hooked in
mag in   0 0 0         0 0 0 hit           # rocked back until it locks
@ac drop mag out+.022 -1.4 -1.6 0.8
@b drop mag out+.024 -0.2 -1.0 2.2
show mag .219
handle bolt-.072 0 0 0 stop
handle bolt-.018 0 0 -10 stop
handle bolt 0 0 0 hit
knock out 0 -0.5 -0.3  -2 0 -3
knock .478 0 0.3 0.2   -2 0 1 6
knock in 0 0.9 -0.7    3.6 -1 4 5.5
@a knock .580 0 1.1 0  2.6 0 2 6
@b knock .588 0 -0.8 0 -2.4 0 -2 5
knock bolt-.02 0 0 -1.2  1.5 0 1 6
knock bolt 0 0.2 1.3   -2.4 0 -3 5
jolt in .2
jolt bolt .25

tac
clip .04 1
clip .14 0
gun 0      0 0 0   0 0 0
gun .06    0.5 -0.8 0   -2 1 5
gun .17    -0.3 7.0 4.6   15 1 -30
gun .25    -0.5 8.2 4.2   19 2 -37
gun .36    0.4 6.0 5   11 1 -28
gun .55    -0.3 7.4 4.3   18 4 -37
gun .70    -0.2 7.0 4.3   17 4 -36
gun .83    -0.5 7.6 4   20 4 -38
gun .90    -0.3 5.4 3.4   12 2 -24
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .01 rest
@ac left .16 out+.035 tear arc -2 -1 0
@b left out-.02 out+.012 chop hit arc -3 -2 0 open .1
left .375 .385 pouch open .3
left .392 in+.02 grab
left 1 1 rest arc -3 0 0
mag out-.02 0 0 0      0 0 0 stop
@ac mag out+.008 0 -0.8 0.6   20 0 0
@ac mag out+.035 -3 -7 2   30 0 10
@b mag out+.018 0 -1.2 1.5   26 0 0
@b mag out+.036 -0.3 -5 5    48 0 4
mag .386 -17.6 -22.1 1.5   -20 20 20 jump body
mag .395 -17.6 -22.1 1.5   -20 20 20 body
mag .53 -8 -12 -1     30 0 22
mag .64 -1.5 -5 0.8   28 0 5
mag .70 0 -1.2 0.4    23 0 0
mag .735 0 -0.5 0.2    20 0 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.035 -1.4 -1.6 0.8
@b drop mag out+.036 -0.2 -1.0 2.2
show mag .388
knock out 0 -0.5 -0.3  -2 0 -3
knock .73 0 0.3 0.2    -2 0 1 6
knock in 0 0.9 -0.7    3.6 -1 4 5.5
jolt in .2
";
    }
}
