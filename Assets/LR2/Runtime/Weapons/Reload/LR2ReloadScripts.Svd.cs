namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Svd = @"
reload SVD
overclip
variations 3
pivot 0 -3 -6
part mag Mag pivot 0 -2.1 6.3             # its front lip
part handle Charge
box mag -1.2 -10.9 -1.9  1.2 -2.1 6.8

grip grab  on mag at -2.0 -11.5 1.4    fingers 0.95 0.10 0.30   palm -0.05 1 0.05   wrap     # the short box lies in the hand, palm under its foot
grip tear  on mag at -1.4 -8.2 1    fingers 0.10 0.10 0.98   palm 1 0.05 0       wrap
grip heel  on mag at 0 -11 1.8       fingers 0.55 0.10 0.82   palm -0.1 1 0.15    flat
grip chop  on gun at -0.8 -6.2 -2.8    fingers 0.75 0.10 0.65   palm 0.15 0.6 0.9   flat
grip rack  on handle at 4.0 0.1 10.2  fingers -0.50 0.52 0.68  palm -0.50 0.25 -0.80 right hook thumbat 0.8 40
grip fly   on gun  at 9 -7.5 -4        fingers -0.45 0.3 0.85   palm -0.85 0.1 -0.45 right relaxed
grip pouch body   at -19 -38 -5       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed
hold grab

empty
clip .02 1
clip .075 0
gun 0      0 0 0   0 0 0
gun .04    0.3 -1.5 0   -2 1 4
gun .095   -0.2 6.4 1.0   11 2 -24          # long and heavy: it comes up slowly and the muzzle trails
gun .15    -0.3 7.6 0.6   15 3 -30
gun .21    0.3 6.2 1.2   12 2 -26
gun .28    0.5 4.9 1.8   8 1 -22
gun .37    -0.3 7.2 0.8   15 4 -32
gun .45    -0.2 6.8 0.9   14 4 -30
gun .51    -0.3 7.5 0.6   17 5 -33
gun .61    -0.2 6.4 0.9   13 3 -27
gun .69    -3.0 2.8 0.5   6 0 8
gun .775   -7.0 1.2 1.5   8 0 42
gun .87    -7.0 1.5 1.5   9 1 43
gun .935   -2.2 0.6 0.5   4 1 11
gun 1      0 0 0   0 0 0 stop
right 0 .64 rest
right bolt-.084 bolt-.014 rack arc 5 -2 0 open .45
right bolt+.01 bolt+.018 fly via
right .965 1 rest arc 3 1 0 open .3
elbow right .63 0 0 0
elbow right .78 5 -20 -4
elbow right .88 5 -20 -4
elbow right 1 0 0 0
left 0 .008 rest
@ac left .092 out+.022 tear arc -2 -1 0
@b left out-.012 out+.006 chop hit arc -3 -2 0 open .1
left .21 .22 pouch open .3
left .226 in+.012 grab
@a left .585 .59 heel hit arc -1 -6 0 open .1
@b left .585 .592 tear
@a left .67 1 rest arc -4 0 0
@b left .665 1 rest arc -4 0 0
@c left .635 1 rest arc -4 0 0
mag out-.012 0 0 0       0 0 0 stop
@ac mag out+.005 0 -0.6 0.3   16 0 0
@ac mag out+.022 -4 -6 2   24 0 14
@b mag out+.012 0 -1.0 1.0   20 0 0
@b mag out+.024 -0.3 -4.5 4    38 0 4
mag .222 -20 -32 -8    20 0 25 jump body
mag .229 -20 -32 -8    20 0 25 body
mag .305 -11 -13 -6    26 0 26
mag .40 -2.2 -6.0 0.2   26 0 7
mag .455 0 -1.6 0.3    21 0 0
mag .485 0 -0.5 0.1    17 0 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.022 -1.6 -1.4 0.6
@b drop mag out+.024 -0.2 -0.9 1.8
show mag .223
handle bolt-.072 0 0 0 stop
handle bolt-.02 0 0 -9.5 stop
handle bolt 0 0 0 hit
knock out 0 -0.4 -0.2  -1.4 0 -2 3.5
knock .481 0 0.3 0.2   -1.6 0 1 4
knock in 0 0.8 -0.6    2.6 -1 3 3.6
@a knock .586 0 0.9 0  2.0 0 1.6 4
@b knock .589 0 -0.7 0 -1.8 0 -2 4
knock bolt-.02 0 0 -1.0  1.2 0 1 5
knock bolt 0 0.2 1.3   -2.2 0 -2.6 3.8
jolt in .2
jolt bolt .25

tac
clip .04 1
clip .15 0
gun 0      0 0 0   0 0 0
gun .07    0.3 -1.0 0   -2 1 4
gun .19    -0.2 6.2 1.0   11 2 -24
gun .26    -0.3 7.2 0.7   14 3 -29
gun .37    0.4 5.2 1.6   9 1 -23
gun .56    -0.3 7.0 0.9   14 4 -31
gun .70    -0.2 6.7 0.9   14 4 -30
gun .83    -0.3 7.3 0.7   16 5 -32
gun .90    -0.3 5.2 0.8   10 3 -21
gun 1      0 0 0   0 0 0 stop
right 0 1 rest
left 0 .012 rest
@ac left .17 out+.035 tear arc -2 -1 0
@b left out-.02 out+.012 chop hit arc -3 -2 0 open .1
left .38 .39 pouch open .3
left .398 in+.02 grab
left 1 1 rest arc -3 0 0
mag out-.02 0 0 0      0 0 0 stop
@ac mag out+.01 0 -0.6 0.3   16 0 0
@ac mag out+.035 -4 -6 2   24 0 14
@b mag out+.018 0 -1.0 1.0   20 0 0
@b mag out+.036 -0.3 -4.5 4    38 0 4
mag .392 -20 -32 -8    20 0 25 jump body
mag .40 -20 -32 -8    20 0 25 body
mag .525 -10 -11.5 -5     27 0 24
mag .635 -1.6 -5 0.3   25 0 5
mag .70 0 -1.3 0.3    20 0 0
mag .735 0 -0.5 0.1    16 0 0 stop
mag in   0 0 0         0 0 0 hit
@ac drop mag out+.035 -1.6 -1.4 0.6
@b drop mag out+.036 -0.2 -0.9 1.8
show mag .394
knock out 0 -0.4 -0.2  -1.4 0 -2 3.5
knock .73 0 0.3 0.2    -1.6 0 1 4
knock in 0 0.8 -0.6    2.6 -1 3 3.6
jolt in .2
";
    }
}
