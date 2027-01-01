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
grip rack  on handle at 4.3 1.5 7.6   fingers -0.66 0.36 0.64  palm -0.50 0.18 -0.80 right hook thumbat 0.8 40
grip fly   on gun  at 9 -6 -4          fingers -0.45 0.3 0.85   palm -0.85 0.1 -0.45 right relaxed
grip away  body   at -14 -22 4        fingers 0.35 0.2 0.9     palm 0.9 0.3 0      relaxed
grip pouch body   at -19 -38 -5       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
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
gun .675   -2.5 3.0 1.8   9 -2 6
gun .76    -6.0 1.6 2.5   10 2 36
gun .86    -6.0 1.9 2.5   11 3 38
gun .93    -2.0 0.8 0.8   5 1 12
gun 1      0 0 0   0 0 0 stop
right 0 .635 rest
right bolt-.082 bolt-.014 rack arc 5 -1 0 open .4
right bolt+.008 bolt+.016 fly via
right .962 1 rest arc 3 1 0 open .3
elbow right .62 0 0 0
elbow right .78 5 -20 -4
elbow right .88 5 -20 -4
elbow right 1 0 0 0
left 0 .006 rest
@ac left .085 out+.022 tear arc -2 -1 0
@b left out-.012 out+.006 chop hit arc -3 -2 0 open .1
left .205 .215 pouch open .3
left .222 in+.012 grab
@a left .580 .584 heel hit arc -2 -6 0 open .1
@b left .585 .592 grab
@a left .655 1 rest arc -4 0 0
@b left .66 1 rest arc -4 0 0
@c left .62 1 rest arc -4 0 0
mag out-.012 0 0 0       0 0 0 stop
@ac mag out+.004 0 -0.8 0.6   20 0 0
@ac mag out+.022 -3 -7 2   30 0 10
@b mag out+.012 0 -1.2 1.5   26 0 0
@b mag out+.024 -0.3 -5 5    48 0 4
mag .218 -19 -35 -4    25 0 25 jump body
mag .225 -19 -35 -4    25 0 25 body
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
mag .386 -19 -35 -4    25 0 25 jump body
mag .395 -19 -35 -4    25 0 25 body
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
