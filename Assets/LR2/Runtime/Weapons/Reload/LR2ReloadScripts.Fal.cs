namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Fal = @"
reload FAL
overclip
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -3 9.8              # its front lip
part handle ChargingHandle
part knob Handle on handle pivot -2.2 -0.5 11.2     # folds out to the left when it is taken
box mag -1.3 -15.5 2.4  1.3 -4 10.3

grip grab  on mag at -1.5 -11.5 4.8   fingers 0.10 0.14 0.98   palm 1 0.05 0       wrap
grip tear  on mag at -1.5 -9.5 4.4    fingers 0.10 0.10 0.98   palm 1 0.1 0        wrap
grip heel  on mag at 0 -15.4 6.2      fingers 0.50 0.08 0.85   palm -0.1 1 0.15    flat
grip chop  on gun at -0.8 -5.8 1.2    fingers 0.75 0.10 0.65   palm 0.15 0.6 0.9   flat
grip rack  on handle at -3.1 -0.4 12.6  fingers 0.50 0.62 0.60   palm 0.62 0.05 -0.78 hook curl 66 95 68 thumbat 0.7 40
grip fly   on gun  at -6.5 -1.5 3     fingers 0.30 0.30 0.90   palm 0.94 0.0 -0.2     relaxed curl 34 46 26 thumbat 0.55 25
grip loose on gun  at -8 -6.5 9       fingers 0.42 0.42 0.80   palm 0.85 -0.1 -0.45   relaxed curl 34 46 26 thumbat 0.55 25
grip pouch body   at -17 -34 -1   fingers 0.38 0.17 0.91   palm 0.83 0.37 -0.42   relaxed
hold grab

empty
clip .02 1
clip .075 0
gun 0      0 0 0   0 0 0
gun .035   0.5 -1.3 0   -3 1 6
gun .085   -0.2 7.0 3.2   14 2 -28
gun .125   -0.5 8.0 2.8   18 3 -35
gun .185   0.5 6.0 3.6   12 1 -28
gun .25    0.6 4.6 4.0   8 1 -24
gun .33    -0.4 7.4 3.0   17 4 -36
gun .40    -0.2 6.9 3.2   16 4 -34
gun .455   -0.5 7.6 2.9   19 5 -37
gun .56    0.0 6.4 3.4   13 4 -28
gun .66    1.0 5.6 3.6   9 5 -16
gun .77    1.2 5.8 3.6   10 5 -15
gun .87    0.6 3.6 1.8   6 2 -9
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .007 rest
@ac left .082 out+.024 tear arc -2 -1 0
@b left out-.012 out+.007 chop hit arc -3 -2 0 open .1
left .195 .205 pouch open .3
left .212 in+.012 grab
@a left .532 .537 heel hit arc -2 -6 0 open .1
@b left .53 .538 grab
left .605 .61 loose via arc -2 -2 0 open 0
left bolt-.10 bolt-.014 rack arc -1 0 0 open 0
left bolt+.008 bolt+.016 fly via
left .92 1 rest arc -3 0 0 open 0
mag out-.012 0 0 0       0 0 0 stop
@ac mag out+.005 0 -0.6 0.4   18 0 0
@ac mag out+.024 -3.5 -7 2   27 0 12
@b mag out+.013 0 -1.0 1.2   24 0 0
@b mag out+.026 -0.3 -4.8 4.5    44 0 4
mag .207 -16.7 -22.5 -5.6   0 20 20 jump body
mag .215 -16.7 -22.5 -5.6   0 20 20 body
mag .28  -10 -14 -4    26 0 26
mag .36  -2 -6.5 0.5   26 0 7
mag .405 0 -1.7 0.4    21 0 0
mag .43  0 -0.5 0.1    18 0 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.024 -1.4 -1.7 0.8
@b drop mag out+.026 -0.2 -1.0 2.0
show mag .208
handle bolt-.072 0 0 0 stop
handle bolt-.018 0 0 -10 stop
handle bolt 0 0 0 hit
knob bolt-.11 0 0 0   0 0 0 stop
knob bolt-.082 0 0 0  0 -72 0 stop
knob bolt+.03 0 0 0  0 -72 0 stop
knob bolt+.09 0 0 0   0 0 0
knock out 0 -0.5 -0.3  -1.8 0 -3 4.5
knock .426 0 0.3 0.2   -1.8 0 1 5
knock in 0 0.9 -0.7    3.2 -1 3.5 4.8
@a knock .533 0 1.1 0  2.4 0 2 5
@b knock .534 0 -0.8 0 -2.2 0 -2 5
knock bolt-.018 0 0 -1.3  1.5 -1 -1 6
knock bolt 0 0.2 1.5   -2.6 1 3 4.6
jolt in .2
jolt bolt .25

tac
clip .04 1
clip .14 0
gun 0      0 0 0   0 0 0
gun .06    0.5 -0.9 0   -2 1 5
gun .17    -0.3 6.8 3.2   13 1 -28
gun .255   -0.5 7.9 2.8   17 2 -34
gun .36    0.5 5.4 3.8   10 1 -26
gun .55    -0.3 7.2 3.0   16 4 -35
gun .69    -0.2 6.8 3.2   15 4 -33
gun .815   -0.5 7.4 2.9   18 5 -35
gun .89    -0.3 5.2 2.4   11 2 -22
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .01 rest
@ac left .165 out+.035 tear arc -2 -1 0
@b left out-.02 out+.012 chop hit arc -3 -2 0 open .1
left .385 .395 pouch open .3
left .402 in+.02 grab
left 1 1 rest arc -3 0 0
mag out-.02 0 0 0      0 0 0 stop
@ac mag out+.008 0 -0.6 0.4   18 0 0
@ac mag out+.035 -3.5 -7 2   27 0 12
@b mag out+.018 0 -1.0 1.2   24 0 0
@b mag out+.036 -0.3 -4.8 4.5    44 0 4
mag .396 -16.7 -22.5 -5.6   0 20 20 jump body
mag .405 -16.7 -22.5 -5.6   0 20 20 body
mag .53 -9 -12.5 -4     27 0 24
mag .63 -1.5 -5.2 0.5   26 0 5
mag .69 0 -1.3 0.3    20 0 0
mag .725 0 -0.5 0.1    17 0 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.035 -1.4 -1.7 0.8
@b drop mag out+.036 -0.2 -1.0 2.0
show mag .398
knock out 0 -0.5 -0.3  -1.8 0 -3 4.5
knock .72 0 0.3 0.2    -1.8 0 1 5
knock in 0 0.9 -0.7    3.2 -1 3.5 4.8
jolt in .2
";
    }
}
