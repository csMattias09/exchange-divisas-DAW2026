-- =====================================================================
-- X-Chang | Datos de referencia (catalogos) necesarios para que la API funcione.
-- No contiene usuarios ni datos personales. Sin estos catalogos el registro
-- falla ("Rol USU no configurado", "Seleccione un pais").
-- =====================================================================

insert into public.roles (rolid, nombre) overriding system value values
  (1, 'USU'), (2, 'ADM');

insert into public.monedas (monedaid, codigoiso, nombre, tipo, activa) overriding system value values
  (1,'USD','Dolar estadounidense','Internacional',true),
  (2,'EUR','Euro','Internacional',true),
  (3,'GBP','Libra esterlina','Internacional',true),
  (4,'CHF','Franco suizo','Internacional',true),
  (5,'JPY','Yen japones','Internacional',true),
  (6,'HKD','Dolar de Hong Kong','Internacional',true),
  (7,'CAD','Dolar canadiense','Internacional',true),
  (8,'CNY','Yuan chino','Internacional',true),
  (9,'AUD','Dolar australiano','Internacional',true),
  (10,'RUB','Rublo ruso','Internacional',true),
  (11,'PEN','Sol peruano','Latinoamericana',true),
  (12,'ARS','Peso argentino','Latinoamericana',true),
  (13,'BOB','Boliviano','Latinoamericana',true),
  (14,'BRL','Real brasileno','Latinoamericana',true),
  (15,'CLP','Peso chileno','Latinoamericana',true),
  (16,'COP','Peso colombiano','Latinoamericana',true),
  (17,'CRC','Colon costarricense','Latinoamericana',true),
  (18,'CUP','Peso cubano','Latinoamericana',true),
  (19,'GTQ','Quetzal guatemalteco','Latinoamericana',true),
  (20,'HNL','Lempira hondureno','Latinoamericana',true),
  (21,'MXN','Peso mexicano','Latinoamericana',true),
  (22,'NIO','Cordoba nicaraguense','Latinoamericana',true),
  (23,'PAB','Balboa panameno','Latinoamericana',true),
  (24,'PYG','Guarani paraguayo','Latinoamericana',true),
  (25,'DOP','Peso dominicano','Latinoamericana',true),
  (26,'UYU','Peso uruguayo','Latinoamericana',true),
  (27,'HTG','Gourde haitiano','Latinoamericana',true),
  (28,'SRD','Dolar surinames','Latinoamericana',true),
  (29,'VES','Bolivar venezolano','Latinoamericana',true);

insert into public.paises (paisid, nombre, monedaid) overriding system value values
  (1,'Peru',11),
  (2,'Estados Unidos',1),
  (3,'Espana',2),
  (4,'Mexico',21),
  (5,'Argentina',12),
  (6,'Brasil',14),
  (7,'Chile',15),
  (8,'Colombia',16),
  (9,'Canada',7),
  (10,'Reino Unido',3);

insert into public.tiposnotificacion (tiponotificacionid, nombre, descripcion, activo) overriding system value values
  (1,'VOUCHER_DEPOSITO','Voucher de deposito completado',true),
  (2,'VOUCHER_RETIRO','Voucher de retiro completado',true),
  (3,'PROGRESO_ORDEN','Progreso o completitud de orden de compra',true),
  (4,'PROGRESO_OFERTA','Progreso o completitud de oferta de venta',true),
  (5,'CAMBIO_ESTADO_CUENTA','Restriccion o habilitacion de cuenta',true);

insert into public.metodospago (metodopagoid, nombre, tipo, comisionporcentaje, comisionfija, activo) overriding system value values
  (1,'PayPal','Ambos',3.5000,0,true),
  (2,'Visa','Ambos',2.5000,0,true),
  (3,'Yape','Ambos',0.0000,0,true);

-- PayPal (1) y Visa (2) disponibles en los 10 paises.
insert into public.metodospagopais (metodopagoid, paisid, activo)
select m.metodopagoid, p.paisid, true
from public.metodospago m
cross join public.paises p
where m.metodopagoid in (1, 2);

insert into public.configuracionsistema (clave, valor, descripcion) values
  ('DepositoComisionPorcentaje','0','Comisión porcentual por depósito'),
  ('DepositoComisionFija','0','Comisión fija por depósito'),
  ('RetiroComisionPorcentaje','0','Comisión porcentual por retiro'),
  ('RetiroComisionFija','0','Comisión fija por retiro');

-- Todos los pares ordenados entre las 29 monedas: 29 x 28 = 812 pares.
insert into public.paresmoneda (monedaorigenid, monedadestinoid, activo)
select o.monedaid, d.monedaid, true
from public.monedas o
join public.monedas d on d.monedaid <> o.monedaid
order by o.monedaid, d.monedaid;

-- Las filas anteriores usaron ids explicitos: se alinean las secuencias de identidad.
select setval(pg_get_serial_sequence('public.roles', 'rolid'), (select max(rolid) from public.roles));
select setval(pg_get_serial_sequence('public.monedas', 'monedaid'), (select max(monedaid) from public.monedas));
select setval(pg_get_serial_sequence('public.paises', 'paisid'), (select max(paisid) from public.paises));
select setval(pg_get_serial_sequence('public.tiposnotificacion', 'tiponotificacionid'), (select max(tiponotificacionid) from public.tiposnotificacion));
select setval(pg_get_serial_sequence('public.metodospago', 'metodopagoid'), (select max(metodopagoid) from public.metodospago));
