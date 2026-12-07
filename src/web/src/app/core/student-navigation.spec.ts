import { StudentNavigation } from './student-navigation';

describe('Navegación principal del alumno', () => {
  afterEach(() => localStorage.clear());
  it('recuerda la última vista por alumno y no recuerda rutas ajenas', () => {
    const navigation = new StudentNavigation();
    navigation.remember(1, '/rutinas/24');
    expect(navigation.landing(1)).toBe('/rutinas');
    expect(navigation.landing(2)).toBe('/');
    navigation.remember(1, '/login'); expect(navigation.landing(1)).toBe('/rutinas');
    navigation.remember(1, '/'); expect(navigation.landing(1)).toBe('/');
  });
});
