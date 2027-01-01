namespace LR2.Weapons.Reload
{
    internal static partial class LR2ReloadScripts
    {
        private const string Talon = @"
reload TALON .44
variations 3
pivot 0 -4 -4
part cyl Moving pivot -0.4 1.8 0
part rod Ejector on cyl
part rounds Rounds on cyl
part loader SpeedLoader pivot 0 4.3 -2
part tips LoaderRounds on loader
box loader -1.95 2.35 -4.9  1.95 6.25 -1.3
box cyl -2.1 2.2 -1.1  2.1 6.4 4.4

grip under  on gun at -0.2 3.3 11      fingers 0.80 0.05 0.60   palm -0.15 1 0      relaxed curl 52 62 40
grip shove  on cyl at 1.6 5.9 1.8      fingers -0.10 0.85 0.5   palm -0.9 0 0       thumb
grip punch  on rod at 0 4.3 11.2       fingers 0.75 0.25 0.55   palm 0.4 0.1 -0.9       flat curl 4 16 10 thumbat 2 0
grip drum   on loader at -0.3 6.25 -3.4  fingers 0.49 -0.23 0.85  palm 0.04 -1 -0.05  wrap curl 46 60 30
grip seat  on rounds at 0.3 5.2 -1.3  fingers 0.24 -0.27 0.93  palm 0.03 -0.9 -0.3   thumb
grip ready  on gun at -5.4 2.6 1.4    fingers 0.12 0.42 0.90   palm 0.98 0.2 0     flat curl 10 22 12 thumbat 2 0
grip close  on gun at -2.3 4.0 1.4    fingers 0.06 0.24 0.97   palm 1 0 0          flat curl 8 18 10 thumbat 2 0
grip away  on gun at -11 1.5 0        fingers 0.25 0.35 0.90   palm 0.95 0.3 0     relaxed curl 28 40 24
grip pouch  body   at -15 -32 -4       fingers 0.35 -0.8 0.45   palm 0.8 0.4 0      relaxed

empty
gun 0     0 0 0         0 0 0
gun .035  0.4 -1 0      -5 0 4
gun .085  -4.5 5 4      22 6 -24
gun .125  -5 6.5 4      48 6 -20
gun .155  -5 7.5 4      74 4 -12
gun .20   -5 8.2 4      70 5 -14
gun .235  -5 8.4 4      72 4 -12
gun .31   -4.5 5.6 5    8 6 -22
gun .40   -5.2 8.0 4    -17 8 -30
gun .47   -5.1 7.0 4.6  -22 9 -25
gun .53   -5.2 7.6 4    -20 8 -30
gun .60   -5 7.0 4.4    -13 8 -27
gun .70   -5 7.2 4      -6 7 -28
gun .79   -4.9 6.6 3.4  8 5 -22
gun .865  -4.4 5.6 3    8 4 -34
gun .90   -3 3.8 2      5 2 -8
gun 1     0 0 0         0 0 0   stop
right 0 1 rest
left 0 .006 rest
left .062 .115 under arc -3 0 0 open .2
left .140 .146 punch arc -5 5 4 open 0
left .150 .156 punch hit open 0
@ab left .188 .193 punch arc -1 4 3 open 0
@ab left .204 .210 punch hit open 0
left .335 .342 pouch arc -6 -3 0 open .15
left .345 .64 drum
left .705 .71 seat arc -4 0 -3 open 0
left .725 .745 seat hit open 0
left .825 .83 away via arc -3 0 0 open 0
left bolt-.024 bolt-.018 ready arc -1 0 0 open 0
left bolt bolt+.014 close hit open 0
left .96 1 rest arc -2 -2 0 open .05
cyl .082 0 0 0          0 0 0 stop
cyl .112 0 0 0          0 0 82 hit
cyl .705 0 0 0          0 0 82 stop
cyl .80  0 0 0          0 0 82 stop
cyl bolt-.018 0 0 0     0 0 80 stop
cyl bolt 0 0 0          0 0 0 hit
rod .148 0 0 0          0 0 0 stop
rod .153 0 0 -2.3       0 0 0 hit
rod .178 0 0 0          0 0 0 stop
@ab rod .202 0 0 0          0 0 0 stop
@ab rod .207 0 0 -2.3       0 0 0 hit
@ab rod .232 0 0 0          0 0 0 stop
hide rounds out
show rounds .60
loader .340 -14 -31 -6  0 0 82 jump body
loader .346 -14 -31 -6  0 0 82 body
loader .43 -9 -9 -9     10 20 82
loader .49 -4 -2.4 -6   4 6 82
loader .515 -2.82 -1.76 -3.6  0 0 82 stop
loader in -2.82 -1.76 0  0 0 82 hit
loader .562 -2.82 -1.76 0  0 0 82 stop
loader .595 -2.82 -1.76 0  0 0 118 stop
loader .615 -2.9 -2 -1.6  0 0 118
@ac loader .65 -8 -3.5 -5  20 30 118
@b loader .65 -5 -7 -4  -20 10 118
hide loader 0
hide tips 0
show loader .343
show tips .343
hide tips .60
@ac drop loader .645 -1.5 0.4 0.4
@b drop loader .645 -0.3 -1.2 -0.2
knock .112 -0.5 0 0     0 0 4 6
knock .152 0 -0.8 -0.5  -4 0 0 5
@ab knock .206 0 -0.8 -0.5  -4 0 0 5
knock in 0 0 0.9        -3 0 2 5.5
knock .722 0 0 0.7       -2.5 0 1 6
knock bolt 0.9 0 0      0 2 -7 4.8
jolt out .15
jolt in .12
jolt bolt .25

tac
gun 0     0 0 0         0 0 0
gun .05   0.4 -0.9 0    -5 0 4
gun .15   -4.5 5.4 4    26 6 -23
gun .215  -5 6.8 4      56 5 -18
gun .262  -5 7.8 4      72 4 -12
gun .31   -5 7.6 4      58 5 -15
gun .42   -4.6 5.6 5    0 7 -24
gun .50   -5.1 7.0 4.5  -19 8 -25
gun .60   -5.2 7.6 4    -18 8 -29
gun .70   -5 7 4.2      -10 8 -27
gun .80   -4.9 6.8 3.8  4 6 -28
gun .90   -4 5 2.6      7 4 -31
gun .95   -2.4 3 1.6    5 2 -10
gun 1     0 0 0         0 0 0 stop
right 0 1 rest
left 0 .005 rest
left .11 .20 under arc -3 0 0 open .2
left .238 .243 punch arc -5 5 4 open 0
left out+.002 out+.012 punch hit open 0
left .43 .44 pouch arc -6 -3 0 open .15
left .445 .735 drum
left .885 .895 ready arc -6 -1 0 open 0
left in in+.012 close hit open 0
left 1 1 rest arc -2 -2 0 open .05
cyl .145 0 0 0          0 0 0 stop
cyl .20  0 0 0          0 0 82 hit
cyl .89  0 0 0          0 0 82 stop
cyl in   0 0 0          0 0 0 hit
rod out-.002 0 0 0      0 0 0 stop
rod out+.006 0 0 -2.3   0 0 0 hit
rod .31 0 0 0           0 0 0 stop
hide rounds out
show rounds .705
loader .435 -14 -31 -6  0 0 82 jump body
loader .447 -14 -31 -6  0 0 82 body
loader .53 -9 -9 -9     10 20 82
loader .60 -4 -2.4 -6   4 6 82
loader .63 -2.82 -1.76 -3.6  0 0 82 stop
loader .67 -2.82 -1.76 0  0 0 82 hit
loader .705 -2.82 -1.76 0  0 0 102 stop
loader .722 -2.9 -2 -1  0 0 102
@ac loader .745 -6 -4 -4  15 25 102
@b loader .745 -5 -7 -4  -20 10 102
hide loader 0
hide tips 0
show loader .44
show tips .44
hide tips .705
@ac drop loader .742 -1.5 0.2 0.4
@b drop loader .742 -0.3 -1.4 -0.2
knock .20 -0.5 0 0      0 0 4 6
knock out 0 -0.9 -0.5   -4 0 0 5
knock .67 0 0 0.9       -3 0 2 5.5
knock in 0.9 0 0        0 2 -6 5
jolt out .15
jolt in .2
";
    }
}
