export function FallbackTower() {
  const iso = (x: number, y: number, z: number): [number, number] => [
    300 + (x - z) * 17,
    330 + (x + z) * 8.5 - y * 24,
  ];

  const corners: [number, number][] = [
    [-8, -5],
    [8, -5],
    [8, 5],
    [-8, 5],
  ];
  const colPositions: [number, number][] = [
    [-8, 5],
    [0, 5],
    [8, 5],
    [8, -5],
    [8, 0],
  ];

  return (
    <svg className="flat" viewBox="0 0 600 440" aria-hidden="true">
      {Array.from({ length: 11 }, (_, i) => {
        const planned = i > 5;
        const pts = corners.map(([x, z]) => iso(x, i * 1.5, z).join(",")).join(" ");
        return (
          <g key={i} className={planned ? "ghost" : undefined}>
            {i > 0 &&
              colPositions.map(([x, z], j) => {
                const a = iso(x, i * 1.5, z);
                const b = iso(x, i * 1.5 - 1.5, z);
                return <line key={j} x1={a[0]} y1={a[1]} x2={b[0]} y2={b[1]} />;
              })}
            <polygon points={pts} />
          </g>
        );
      })}
    </svg>
  );
}
